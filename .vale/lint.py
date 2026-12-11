"""Run Vale over this repository: the Markdown docs, the prose in the XML, and the comments in the C# code.

Usage, from the repository root (Python 3, no packages):

    python3 .vale/lint.py [file ...]

From a subfolder, give the script's path instead (python3 ../../.vale/lint.py); file names are relative to the
current folder. With no files it checks every Markdown, XML and C# file in the repository, committed or not, except
those git ignores and the test fixtures in .vale/tests. It prints one alert per line,
file:line:column: level: rule: message, with paths relative to the current folder, and exits 1 when any alert is
an error (spelling or a term's case), 2 when a file is missing or Vale fails.

Markdown and XML go to Vale as they are (.vale.ini says how). C# doesn't: Vale reads doc comments badly. After a
tag such as <paramref name="pawn"/> the rest of the line goes unchecked, and the text inside <param> and <returns>
is skipped. So each C# file's comments are copied into a Markdown file, on the same lines, with doc tags turned
into code spans (<paramref name="pawn"/> becomes `pawn`, <c>x</c> becomes `x`) and code and strings left out.
Those copies are linted with .vale.ini's Markdown rules, and the alerts are reported at the C# file's own lines
and columns.
"""

import json
import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.realpath(
    subprocess.run(
        ["git", "rev-parse", "--show-toplevel"],
        capture_output=True,
        text=True,
        check=True,
        cwd=os.path.dirname(os.path.abspath(__file__)),
    ).stdout.strip()
)
CONFIG = os.path.join(ROOT, ".vale.ini")

# Doc-comment markup, replaced by text of the same length so that columns still match the C# file.
REFERENCE = re.compile(
    r'<(?:see|seealso|paramref|typeparamref)\s+(?:cref|name|langword)="([^"]*)"\s*/>'
)
NAMED_BLOCK = re.compile(r'<(?:param|typeparam)\s+name="([^"]*)"\s*>')
CODE_OPEN, CODE_CLOSE = re.compile(r"<c>"), re.compile(r"</c>")
OTHER_TAG = re.compile(r"</?[A-Za-z][^>]*>")
ENTITY = re.compile(r"&(lt|gt|amp|quot|apos);")
ENTITY_TEXT = {"lt": "<", "gt": ">", "amp": "&", "quot": '"', "apos": "'"}


def padded(text, length):
    return text + " " * (length - len(text)) if len(text) <= length else text[:length]


def markdown_of_doc_text(text):
    """Turns doc-comment markup into Markdown of the same length."""
    text = REFERENCE.sub(
        lambda m: padded("`" + m.group(1) + "`", len(m.group(0))), text
    )
    text = NAMED_BLOCK.sub(
        lambda m: padded("`" + m.group(1) + "`", len(m.group(0))), text
    )
    text = CODE_OPEN.sub("  `", text)
    text = CODE_CLOSE.sub("`   ", text)
    text = OTHER_TAG.sub(lambda m: " " * len(m.group(0)), text)
    return ENTITY.sub(lambda m: padded(ENTITY_TEXT[m.group(1)], len(m.group(0))), text)


def end_of_literal(source, i):
    """Where the string or char literal starting at i ends (just past it), or None if none starts there.

    Knows "...", @"..." and C# 11's raw strings (three or more quotes), each with or without $ for interpolation.
    Verbatim and raw strings can span lines; a regular string or char literal that isn't closed ends with its line.
    An interpolated string's holes ({...}) are skipped as code, so the literals inside them don't end it.
    """
    j = i
    while source.startswith(("$", "@"), j):
        j += 1
    if source.startswith('"', j):
        prefix = source[i:j]
        verbatim, dollars = "@" in prefix, prefix.count("$")
        k = j
        while source.startswith('"', k):
            k += 1
        quotes = k - j
        if quotes >= 3 and not verbatim:
            close = '"' * quotes
            k = j + quotes
            while k < len(source) and not source.startswith(close, k):
                if dollars and source.startswith("{" * dollars, k):
                    # In a run of braces the last `dollars` open the hole; any before them are text.
                    while source.startswith("{", k + dollars):
                        k += 1
                    k = end_of_hole(source, k + dollars, dollars)
                else:
                    k += 1
            return min(k + quotes, len(source))
        k = j + 1
        while k < len(source):
            ch = source[k]
            if ch == '"':
                if verbatim and source.startswith('""', k):
                    k += 2
                    continue
                return k + 1
            if ch == "{" and dollars:
                k = (
                    k + 2
                    if source.startswith("{{", k)
                    else end_of_hole(source, k + 1, 1)
                )
                continue
            if ch == "\n" and not verbatim:
                return k
            k += 2 if ch == "\\" and not verbatim else 1
        return len(source)
    if j == i and source.startswith("'", i):
        k = i + 1
        while k < len(source) and source[k] not in "'\n":
            k += 2 if source[k] == "\\" else 1
        return k + 1 if source.startswith("'", k) else min(k, len(source))
    return None


def end_of_hole(source, k, braces):
    """Where the interpolation hole whose code starts at k ends: just past its `braces` closing braces.

    Brackets are counted and literals skipped, so only the hole's own closing braces end it. A format specifier
    (after a ':' outside brackets) is text up to them. Comments inside a hole are skipped, not checked.
    """
    close = "}" * braces
    depth = 0
    while k < len(source):
        if depth == 0 and source.startswith(close, k):
            return k + braces
        ch = source[k]
        if ch == ":" and depth == 0:
            end = source.find(close, k)
            return len(source) if end < 0 else end + braces
        if source.startswith("//", k):
            end = source.find("\n", k)
            k = len(source) if end < 0 else end
            continue
        if source.startswith("/*", k):
            end = source.find("*/", k + 2)
            k = len(source) if end < 0 else end + 2
            continue
        end = end_of_literal(source, k)
        if end is not None:
            k = end
            continue
        if ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth = max(depth - 1, 0)
        k += 1
    return len(source)


def comment_text(source):
    """The C# source with everything but its comments' text blanked to spaces, so lines and columns still match.

    The comment markers go too (//, ///, /* and */), and so does the '*' that starts a block comment's later lines.
    """
    text = [ch if ch == "\n" else " " for ch in source]
    i = 0
    while i < len(source):
        if source.startswith("//", i):
            start = i + (3 if source.startswith("///", i) else 2)
            end = source.find("\n", start)
            end = len(source) if end < 0 else end
            text[start:end] = source[start:end]
            i = end
        elif source.startswith("/*", i):
            start = i + 2
            end = source.find("*/", start)
            end = len(source) if end < 0 else end
            text[start:end] = source[start:end]
            for line in re.finditer(r"\n[ \t]*\*(?!/)", source[start:end]):
                text[start + line.end() - 1] = " "
            i = end + 2
        else:
            end = end_of_literal(source, i)
            i = i + 1 if end is None else end
    return "".join(text)


def comment_markdown(path):
    """The comments of a C# file as Markdown, one line per source line, and each line's column offset."""
    with open(path, encoding="utf-8-sig") as f:
        lines = comment_text(f.read()).split("\n")
    markdown, offsets = [], []
    for line in lines:
        text = markdown_of_doc_text(line)
        # Leading spaces would make an indented code block, which Vale skips.
        indent = len(text) - len(text.lstrip())
        markdown.append(text.strip())
        offsets.append(indent)
    return "\n".join(markdown) + "\n", offsets


def run_vale(paths):
    if not paths:
        return {}
    done = subprocess.run(
        ["vale", "--config=" + CONFIG, "--output=JSON", *paths],
        capture_output=True,
        text=True,
        check=False,
    )
    if done.returncode not in (0, 1) or not done.stdout.strip():
        sys.stderr.write(done.stderr)
        sys.exit(2)
    for line in done.stderr.splitlines():
        if not line.startswith("W101"):
            sys.stderr.write(line + "\n")
    return json.loads(done.stdout)


def repository_files(root=ROOT):
    """Every Markdown, XML and C# file in the repository at root, relative to it: tracked ones and new ones not yet
    added, so that a new file is checked before it is committed. Leaves out what git ignores (build output such as
    obj/), tracked files deleted from the working tree, and the test fixtures in .vale/tests (they hold mistakes on
    purpose)."""
    listed = subprocess.run(
        [
            "git",
            "ls-files",
            "-z",
            "--cached",
            "--others",
            "--exclude-standard",
            "--",
            "*.md",
            "*.xml",
            "*.cs",
            ":(exclude).vale/tests/",
        ],
        capture_output=True,
        text=True,
        check=True,
        cwd=root,
    ).stdout.split("\0")
    return sorted({f for f in listed if f and os.path.isfile(os.path.join(root, f))})


def main(args):
    # File arguments are relative to where the script was started, so resolve them before moving to the root.
    missing = [a for a in args if not os.path.isfile(a)]
    if missing:
        sys.stderr.write("".join(f"{a}: no such file\n" for a in missing))
        return 2
    files = [os.path.relpath(os.path.realpath(a), ROOT) for a in args]
    caller = os.path.realpath(os.getcwd())
    os.chdir(ROOT)
    if not files:
        files = repository_files()
    alerts = []  # (file, line, column, level, check, message)
    for path, found in run_vale([f for f in files if not f.endswith(".cs")]).items():
        for a in found:
            alerts.append(
                (path, a["Line"], a["Span"][0], a["Severity"], a["Check"], a["Message"])
            )
    csharp = [f for f in files if f.endswith(".cs")]
    with tempfile.TemporaryDirectory(prefix="lr-vale-") as tmp:
        copies, offsets = {}, {}
        for path in csharp:
            markdown, offsets[path] = comment_markdown(path)
            # A numbered folder each, so that a path outside the repository (../x.cs) stays inside tmp.
            copy = os.path.join(tmp, str(len(copies)), os.path.basename(path) + ".md")
            os.makedirs(os.path.dirname(copy), exist_ok=True)
            with open(copy, "w", encoding="utf-8") as f:
                f.write(markdown)
            copies[os.path.realpath(copy)] = path
        for copy, found in run_vale(list(copies)).items():
            path = copies[
                os.path.realpath(
                    copy if os.path.isabs(copy) else os.path.join(ROOT, copy)
                )
            ]
            for a in found:
                column = a["Span"][0] + offsets[path][a["Line"] - 1]
                alerts.append(
                    (path, a["Line"], column, a["Severity"], a["Check"], a["Message"])
                )
    for path, line, column, level, check, message in sorted(alerts):
        shown = os.path.relpath(os.path.join(ROOT, path), caller)
        print(f"{shown}:{line}:{column}: {level}: {check}: {message}")
    return 1 if any(a[3] == "error" for a in alerts) else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
