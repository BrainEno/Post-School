#!/usr/bin/env python3
"""Reading C# the way a compiler roughly does: comments gone, string literals kept.

Two gates need this. The font gate asks what copy the UI can put on screen, and must not count prose in a
doc comment as copy the face has to cover -- nor a ``<b>`` written in an explanation as a request for a
bold face. The dialogue panel gate asks what the presenter's *code* does, and must be neither satisfied
nor provoked by a comment that mentions the statement it is checking. Both therefore need the same rule:
only string literals in code are evidence, and comments are invisible.

Written once on purpose. A comment stripper held twice drifts, and the drift is invisible: one gate starts
firing on prose while the other stops firing on code, and both still print "ok".
"""

from __future__ import annotations

import re

# A plain literal, a verbatim @"..." literal, or a raw string. Enough for this project's C#, which has no
# interpolated raw strings; anything else is read as code and simply will not be counted as copy.
STRING_LITERAL = re.compile(r'@"(?:[^"]|"")*"'
                            r"|/\*(?:[^*/]|\*(?!/)|/(?!/))*\*/"
                            r'|"(?:[^"\\]|\\.)*"')


def code_without_comments(text: str) -> str:
    """``//``, ``///`` and ``/* */`` runs blanked out, string contents preserved.

    Blanking instead of deleting keeps every line and column intact, so a caller can point a problem at a
    line number that still matches the file.
    """
    out: list[str] = []
    i = 0
    n = len(text)
    state = "code"
    while i < n:
        ch = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if state == "code":
            if ch == "/" and nxt == "/":
                state = "line"
                out.append("  ")
                i += 2
                continue
            if ch == "/" and nxt == "*":
                state = "block"
                out.append("  ")
                i += 2
                continue
            if ch == '"':
                if text.startswith('"""', i):
                    state = "verbatim"
                    out.append('"""')
                    i += 3
                    continue
                state = "string"
            out.append(ch)
            i += 1
            continue
        if state == "line":
            if ch == "\n":
                state = "code"
                out.append("\n")
            else:
                out.append(" ")
            i += 1
            continue
        if state == "block":
            if ch == "*" and nxt == "/":
                state = "code"
                out.append("  ")
                i += 2
            else:
                out.append("\n" if ch == "\n" else " ")
                i += 1
            continue
        if state == "verbatim":
            if ch == '"' and nxt == '"':
                out.append('""')
                i += 2
                continue
            if ch == '"':
                state = "code"
            out.append(ch)
            i += 1
            continue
        # state == "string": \-escapes carry through so the literal decoder below can do its own work.
        if ch == "\\":
            out.append(ch)
            if nxt:
                out.append(nxt)
                i += 2
                continue
            i += 1
            state = "code"
            continue
        if ch == '"':
            state = "code"
        out.append(ch)
        i += 1
    return "".join(out)


def decode_literal(raw: str) -> str:
    """The value a literal denotes, with the escapes this project's copy actually uses resolved."""
    if raw.startswith('@'):
        return raw[2:-1].replace('""', '"')
    body = raw[1:-1]
    out: list[str] = []
    i = 0
    while i < len(body):
        ch = body[i]
        if ch == "\\" and i + 1 < len(body):
            nxt = body[i + 1]
            if nxt == "u" and i + 5 < len(body):
                try:
                    out.append(chr(int(body[i + 2:i + 6], 16)))
                    i += 6
                    continue
                except ValueError:
                    pass
            if nxt == "n":
                out.append("\n")
            elif nxt == "t":
                out.append("\t")
            elif nxt == "r":
                pass
            elif nxt in ('"', "\\", "'", "0"):
                out.append("" if nxt == "0" else nxt)
            else:
                out.append(nxt)
            i += 2
            continue
        out.append(ch)
        i += 1
    return "".join(out)


def string_literals(text: str) -> list[tuple[int, str]]:
    """Every string literal in this source, with the line it sits on, comments already gone."""
    code = code_without_comments(text)
    out: list[tuple[int, str]] = []
    for match in STRING_LITERAL.finditer(code):
        value = decode_literal(match.group(0))
        if value:
            out.append((code.count("\n", 0, match.start()) + 1, value))
    return out


def literals_in(fragment: str) -> list[str]:
    """Literals inside one statement or expression, for callers that already sliced the source."""
    return [value for _line, value in string_literals(fragment)]
