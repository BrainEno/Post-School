#!/usr/bin/env python3
"""The smallest TrueType reader this repository needs, in the standard library.

CI installs nothing but numpy for the geometry checks, and a font gate that needs ``fontTools``
would either add a dependency to the one job that has to run anywhere or be silently skipped. What
the gate actually asks of a font file is four numbers and a cmap lookup, and those fit in a hundred
lines of struct-unpacking.

Reads only what it must: the table directory, ``name`` strings (platform 3, UTF-16BE), ``head``
(unitsPerEm), ``OS/2`` (weight class), ``maxp`` (glyph count) and ``cmap`` subtables 4 and 12.
A table it does not model is left out rather than guessed at, so a caller gets ``None`` and the
gate reports the gap instead of inventing a value.
"""

from __future__ import annotations

import struct

# name IDs that matter to a licence audit.
NAME_COPYRIGHT = 0
NAME_FAMILY = 1
NAME_SUBFAMILY = 2
NAME_UNIQUE = 3
NAME_FULL = 4
NAME_LICENSE = 13
NAME_LICENSE_URL = 14


class TtfError(ValueError):
    """The file is not a font this reader can talk about."""


class Font:
    def __init__(self, data: bytes, origin: str = "<bytes>"):
        self.data = data
        self.origin = origin
        self.tables = self._read_directory()

    @classmethod
    def load(cls, path) -> "Font":
        return cls(path.read_bytes(), origin=str(path))

    # -- container --------------------------------------------------------------------------------

    def _read_directory(self) -> dict[str, tuple[int, int]]:
        data = self.data
        if len(data) < 12:
            raise TtfError(f"{self.origin}: too short to hold an offset table")
        sfnt = struct.unpack_from(">I", data, 0)[0]
        if sfnt not in (0x00010000, 0x4F54544F, 0x74727565, 0x43464644):
            raise TtfError(f"{self.origin}: sfnt version 0x{sfnt:08x} is not TrueType/OpenType")
        num_tables = struct.unpack_from(">H", data, 4)[0]
        out: dict[str, tuple[int, int]] = {}
        for i in range(num_tables):
            base = 12 + i * 16
            if base + 16 > len(data):
                raise TtfError(f"{self.origin}: table directory runs past the end of the file")
            tag = data[base:base + 4].decode("latin-1")
            offset, length = struct.unpack_from(">II", data, base + 8)
            if offset + length > len(data):
                raise TtfError(f"{self.origin}: table {tag} points outside the file")
            out[tag] = (offset, length)
        return out

    def _table(self, tag: str) -> bytes | None:
        where = self.tables.get(tag)
        if where is None:
            return None
        offset, length = where
        return self.data[offset:offset + length]

    # -- the four numbers and a lookup -------------------------------------------------------------

    def units_per_em(self) -> int | None:
        head = self._table("head")
        return None if head is None else struct.unpack_from(">H", head, 18)[0]

    def weight_class(self) -> int | None:
        os2 = self._table("OS/2")
        return None if os2 is None else struct.unpack_from(">H", os2, 4)[0]

    def glyph_count(self) -> int | None:
        maxp = self._table("maxp")
        return None if maxp is None else struct.unpack_from(">H", maxp, 4)[0]

    def names(self) -> dict[int, str]:
        """Name records for the Unicode platform (3) and for the Mac platform (0), Latin script.

        Platform 3 is what Windows and every modern stack read; platform 1 is kept because a
        downloaded webfont sometimes ships its strings only there, and a licence name that is
        missing from one platform is a finding, not a silence.
        """
        name = self._table("name")
        out: dict[int, str] = {}
        if name is None or len(name) < 6:
            return out
        count, string_offset = struct.unpack_from(">HH", name, 2)
        base_string = 6 + count * 12
        for i in range(count):
            base = 6 + i * 12
            if base + 12 > len(name):
                break
            pid, eid, lang, nid, length, offset = struct.unpack_from(">HHHHHH", name, base)
            if pid not in (0, 3):
                continue
            start = base_string + offset
            raw = name[start:start + length]
            if len(raw) < length:
                continue
            text = raw.decode("utf-16-be", errors="replace") if pid == 3 else raw.decode("latin-1")
            out.setdefault(nid, text)
        return out

    def vertical_metrics(self) -> dict[str, float]:
        """Line pitch in em, from each of the three places a rasterizer is allowed to read it.

        Unity's legacy ``Text`` takes a line's height from the face rather than from ``fontSize``, and
        which record it honours is engine behaviour this repository cannot check offline. Returning the
        band instead of picking one number is what lets a caller gate on the widest plausible line box
        and still say which record that was.
        """
        upm = self.units_per_em() or 1000
        out: dict[str, float] = {}
        hhea = self._table("hhea")
        if hhea is not None and len(hhea) >= 10:
            asc, desc, gap = struct.unpack_from(">hhh", hhea, 4)
            out["hhea"] = (asc - desc + gap) / upm
            out["hhea_ascender"] = asc / upm
            out["hhea_descender"] = desc / upm
        os2 = self._table("OS/2")
        if os2 is not None and len(os2) >= 78:
            typo_asc, typo_desc, typo_gap = struct.unpack_from(">hhh", os2, 68)
            win_asc, win_desc = struct.unpack_from(">HH", os2, 74)
            out["typo"] = (typo_asc - typo_desc + typo_gap) / upm
            out["win"] = (win_asc + win_desc) / upm
        return out

    def advance_widths(self) -> dict[int, float]:
        """Every mapped codepoint's advance in em, computed once.

        Looked up per character by the panel's wrap model, which runs over every string in every shipped
        script -- so the per-call cost of walking ``cmap`` and ``hmtx`` has to be paid once here.
        """
        cached = getattr(self, "_advances", None)
        if cached is None:
            advances = self._advance_table()
            upm = self.units_per_em() or 1000
            glyphs = self.cmap_glyphs()
            cached = {}
            if advances is not None:
                for code, gid in glyphs.items():
                    if gid < len(advances):
                        cached[code] = advances[gid] / upm
            self._advances = cached
        return cached

    def advance(self, code: int) -> float | None:
        """Horizontal advance of one codepoint, in em, straight from ``cmap`` and ``hmtx``.

        The panel's wrap arithmetic is only as honest as these numbers, and "CJK is one em wide" is a
        convention rather than a measurement -- so the width is looked up. Returns None when the face has
        no mapping, which the caller reports instead of substituting a guess.
        """
        width = self.advance_widths().get(code)
        return width

    def _advance_table(self) -> list[int] | None:
        """``hmtx`` as one advance per glyph, in glyph-id order.

        The layout is a stride trap: each of the first ``numberOfHMetrics`` glyphs owns an
        (advance, leftSideBearing) *pair* -- four bytes, not two -- and only the glyphs past that share
        the last advance and carry a lone bearing. Reading the head of the table as a packed array of
        advances is the tempting version and it returns every other glyph's side bearing as its width,
        which on this face means mistaking a 100-unit bearing for a 1 em advance.
        """
        hmtx, hhea = self._table("hmtx"), self._table("hhea")
        if hmtx is None or hhea is None or len(hhea) < 36:
            return None
        metrics = struct.unpack_from(">H", hhea, 34)[0]
        glyphs = self.glyph_count() or 0
        if metrics == 0:
            return None
        if metrics * 4 > len(hmtx):
            return None
        advances = [struct.unpack_from(">H", hmtx, i * 4)[0] for i in range(metrics)]
        trailing = max(glyphs - metrics, 0)
        if len(hmtx) < metrics * 4 + trailing * 2:
            return None
        advances.extend([advances[-1]] * trailing)
        return advances

    def cmap_glyphs(self) -> dict[int, int]:
        """Codepoint to glyph index, from the Unicode cmap subtables this reader models.

        Memoized: a 10 MB face has 30 890 mappings and a caller that measures a paragraph should not
        re-unpack them per character.
        """
        cached = getattr(self, "_cmap", None)
        if cached is not None:
            return cached
        cached = self._read_cmap()
        self._cmap = cached
        return cached

    def _read_cmap(self) -> dict[int, int]:
        cmap = self._table("cmap")
        found: dict[int, int] = {}
        if cmap is None or len(cmap) < 4:
            return found
        count = struct.unpack_from(">H", cmap, 2)[0]
        subtables = []
        for i in range(count):
            base = 4 + i * 8
            if base + 8 > len(cmap):
                break
            pid, eid, offset = struct.unpack_from(">HHI", cmap, base)
            if pid in (3, 0):
                subtables.append((pid, offset))
        for _pid, offset in subtables:
            if offset + 2 > len(cmap):
                continue
            fmt = struct.unpack_from(">H", cmap, offset)[0]
            if fmt == 4:
                self._cmap_format4(cmap, offset, found)
            elif fmt == 12:
                self._cmap_format12(cmap, offset, found)
        return found

    def cmap(self) -> set[int]:
        """Every codepoint the font claims, from the Unicode subtables.

        Format 12 covers the supplementary planes and format 4 the BMP; those two together are what
        a ``Font`` asset needs to render this project's text. A font whose cmap is some other format
        returns an empty set and the gate says so, rather than reporting coverage it did not read.
        """
        cmap = self._table("cmap")
        found: set[int] = set()
        if cmap is None or len(cmap) < 4:
            return found
        return set(self.cmap_glyphs().keys())

    @staticmethod
    def _cmap_format4(cmap: bytes, offset: int, out: dict[int, int]) -> None:
        """Format 4, both mapping forms: ``idDelta`` alone when ``idRangeOffset`` is zero, and the
        glyph-index array when it is not.

        Reading only the delta is the tempting shortcut and it is wrong for any real font, which is
        why this method walks the array. The sentinel 0xFFFF in the array means "no glyph", and a
        codepoint that reaches it is *not* covered -- which is the whole question the coverage gate
        asks.
        """
        seg_x2 = struct.unpack_from(">H", cmap, offset + 14)[0]
        segments = max(seg_x2 // 2, 0)
        ends_at = offset + 14 + 2
        starts_at = ends_at + seg_x2 + 2
        deltas_at = starts_at + seg_x2
        ranges_at = deltas_at + seg_x2
        for i in range(segments):
            if ranges_at + i * 2 + 2 > len(cmap):
                break
            end = struct.unpack_from(">H", cmap, ends_at + i * 2)[0]
            start = struct.unpack_from(">H", cmap, starts_at + i * 2)[0]
            delta = struct.unpack_from(">h", cmap, deltas_at + i * 2)[0]
            range_offset = struct.unpack_from(">H", cmap, ranges_at + i * 2)[0]
            if start == 0xFFFF or end < start:
                continue
            for code in range(start, min(end, 0xFFFF) + 1):
                if range_offset == 0:
                    glyph = (code + delta) & 0xFFFF
                else:
                    at = ranges_at + i * 2 + range_offset + (code - start) * 2
                    if at + 2 > len(cmap):
                        continue
                    glyph = struct.unpack_from(">H", cmap, at)[0]
                    if glyph == 0xFFFF:
                        continue
                    glyph = (glyph + delta) & 0xFFFF if glyph else 0
                if glyph:
                    out[code] = glyph

    @staticmethod
    def _cmap_format12(cmap: bytes, offset: int, out: dict[int, int]) -> None:
        groups = struct.unpack_from(">I", cmap, offset + 12)[0]
        for i in range(groups):
            base = offset + 16 + i * 12
            if base + 12 > len(cmap):
                break
            start, end, glyph = struct.unpack_from(">III", cmap, base)
            if end < start or glyph == 0:
                continue
            for code in range(start, min(end, 0x10FFFF) + 1):
                out[code] = glyph + (code - start)
