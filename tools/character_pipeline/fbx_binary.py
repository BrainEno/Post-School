#!/usr/bin/env python3
"""A small, self-contained reader for the binary FBX files this repository ships.

Unity cannot parse FBX at runtime. The exporter in ``export_runtime_figures.py``
therefore reads the committed ``Assets/Art/Characters/*/Models/*.fbx`` files here,
in the sandbox, and writes a compact ``.bytes`` resource that the C# runtime can
turn into a ``Mesh``. Keeping the reader in the repository means the offline gate
can re-derive the same geometry on every CI run instead of trusting a label.

This is deliberately *not* a general FBX library. It supports the record layout,
property types and compressed arrays that Blender 7.4 binary exports use, and it
fails loudly on anything it does not understand. The three character files are
the only inputs; no third-party dependency, no bpy, no network access.

Reference layout (FBX 7.4, little endian):

* 23-byte magic, then a uint32 version at offset 23;
* a flat list of root nodes terminated by an all-zero null record;
* each node: end offset, property count, property-list length, name length,
  name, properties, then child nodes until the end offset.

Version 7500 and later widen the three offsets to uint64 and the null record to
25 bytes. Both layouts are handled so a future Blender upgrade does not silently
misread a file.
"""
from __future__ import annotations

import struct
import zlib
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

MAGIC = b"Kaydara FBX Binary  \x00\x1a\x00"
MAGIC_LENGTH = len(MAGIC)
VERSION_OFFSET = MAGIC_LENGTH
HEADER_LENGTH = MAGIC_LENGTH + 4

# Scalar property type -> struct format. Array properties use the lower-case
# spelling of the same letter and carry (count, encoding, compressed length).
SCALAR_FORMATS: dict[str, str] = {
    "Y": "<h",  # int16
    "C": "<?",  # bool
    "I": "<i",  # int32
    "F": "<f",  # float32
    "D": "<d",  # float64
    "L": "<q",  # int64
}
ARRAY_FORMATS: dict[str, str] = {
    "d": "<d",
    "f": "<f",
    "l": "<q",
    "i": "<i",
    "b": "<b",
    "c": "<?",
    "y": "<h",
}


class FbxError(ValueError):
    """Raised when a file is not a supported binary FBX or is truncated."""


@dataclass
class Node:
    """One FBX node: a name, positional properties and child nodes."""

    name: str
    props: list[Any] = field(default_factory=list)
    children: list["Node"] = field(default_factory=list)

    def child(self, name: str) -> "Node | None":
        for candidate in self.children:
            if candidate.name == name:
                return candidate
        return None

    def children_named(self, name: str) -> list["Node"]:
        return [candidate for candidate in self.children if candidate.name == name]

    def require(self, name: str) -> "Node":
        found = self.child(name)
        if found is None:
            raise FbxError(f"FBX node '{self.name}' has no child '{name}'.")
        return found

    def prop(self, index: int) -> Any:
        if index >= len(self.props):
            raise FbxError(f"FBX node '{self.name}' has {len(self.props)} properties, not {index + 1}.")
        return self.props[index]


class _Reader:
    def __init__(self, data: bytes, version: int) -> None:
        self.data = data
        self.offset = HEADER_LENGTH
        self.version = version
        self.wide = version >= 7500
        self.null_record = b"\x00" * (25 if self.wide else 13)

    def _take(self, count: int) -> bytes:
        end = self.offset + count
        if count < 0 or end > len(self.data):
            raise FbxError(f"FBX record at byte {self.offset} wants {count} bytes; file has {len(self.data)}.")
        chunk = self.data[self.offset:end]
        self.offset = end
        return chunk

    def _unpack(self, fmt: str) -> Any:
        return struct.unpack(fmt, self._take(struct.calcsize(fmt)))[0]

    def u8(self) -> int:
        return self._unpack("<B")

    def u32(self) -> int:
        return self._unpack("<I")

    def u64(self) -> int:
        return self._unpack("<Q")

    def offset_field(self) -> int:
        return self.u64() if self.wide else self.u32()

    def property(self) -> Any:
        kind = chr(self.u8())
        if kind in SCALAR_FORMATS:
            return self._unpack(SCALAR_FORMATS[kind])
        if kind in ("S", "R"):
            length = self.u32()
            return self._take(length)
        if kind in ARRAY_FORMATS:
            count = self.u32()
            encoding = self.u32()
            compressed = self.u32()
            raw = self._take(compressed)
            if encoding == 1:
                try:
                    raw = zlib.decompress(raw)
                except zlib.error as error:
                    raise FbxError(f"FBX compressed array of type '{kind}' is corrupt: {error}") from error
            elif encoding != 0:
                raise FbxError(f"FBX array uses unsupported encoding {encoding}.")
            fmt = ARRAY_FORMATS[kind]
            expected = struct.calcsize(fmt) * count
            if len(raw) != expected:
                raise FbxError(
                    f"FBX array of type '{kind}' declares {count} items ({expected} bytes) "
                    f"but carries {len(raw)} bytes."
                )
            return list(struct.unpack("<" + fmt.lstrip("<") * count, raw))
        raise FbxError(f"Unsupported FBX property type '{kind}' at byte {self.offset - 1}.")

    def at_null_record(self) -> bool:
        return self.data[self.offset:self.offset + len(self.null_record)] == self.null_record

    def node(self) -> Node:
        end = self.offset_field()
        property_count = self.offset_field()
        property_length = self.offset_field()
        name_length = self.u8()
        name = self._take(name_length).decode("latin-1")
        property_start = self.offset
        props = [self.property() for _ in range(property_count)]
        if self.offset - property_start != property_length:
            raise FbxError(
                f"FBX node '{name}' declared {property_length} property bytes but read "
                f"{self.offset - property_start}."
            )
        children: list[Node] = []
        while self.offset < end:
            if self.at_null_record():
                self.offset += len(self.null_record)
                break
            children.append(self.node())
        if self.offset != end:
            raise FbxError(f"FBX node '{name}' ends at byte {self.offset}, expected {end}.")
        return Node(name, props, children)

    def root(self) -> Node:
        children: list[Node] = []
        while self.offset < len(self.data):
            if self.at_null_record():
                break
            children.append(self.node())
        return Node("<root>", [], children)


@dataclass(frozen=True)
class Document:
    version: int
    root: Node

    @property
    def objects(self) -> Node:
        return self.root.require("Objects")

    @property
    def connections(self) -> Node:
        return self.root.require("Connections")

    def object_by_id(self, object_id: int) -> Node | None:
        for node in self.objects.children:
            if node.props and isinstance(node.props[0], int) and node.props[0] == object_id:
                return node
        return None


def parse_bytes(data: bytes) -> Document:
    if not data.startswith(MAGIC):
        raise FbxError("Not a Kaydara binary FBX file (ASCII FBX is not supported).")
    if len(data) < HEADER_LENGTH:
        raise FbxError("FBX header is truncated.")
    version = struct.unpack_from("<I", data, VERSION_OFFSET)[0]
    if version < 7000:
        raise FbxError(f"FBX version {version} is older than the 7.x binary layout this reader supports.")
    return Document(version, _Reader(data, version).root())


def parse_file(path: str | Path) -> Document:
    return parse_bytes(Path(path).read_bytes())


def fbx_name(value: Any) -> str:
    """The readable part of an FBX object name such as ``b'Q\\x00\\x01Model'``."""
    if isinstance(value, bytes):
        return value.split(b"\x00", 1)[0].decode("utf-8", errors="replace")
    return str(value).split("\x00", 1)[0]


def as_text(value: Any) -> str:
    if isinstance(value, bytes):
        return value.decode("utf-8", errors="replace")
    return str(value)


def numeric_array(node: Node, child_name: str) -> list[float] | list[int]:
    child = node.child(child_name)
    if child is None or not child.props or not isinstance(child.props[0], list):
        raise FbxError(f"FBX node '{node.name}' has no numeric array '{child_name}'.")
    return child.props[0]


def connection_pairs(document: Document) -> list[tuple[str, int, int, str | None]]:
    """Flatten ``Connections`` into ``(kind, child, parent, property)`` tuples."""
    pairs: list[tuple[str, int, int, str | None]] = []
    for connection in document.connections.children:
        if connection.name != "C" or len(connection.props) < 3:
            continue
        kind = as_text(connection.props[0])
        child = connection.props[1]
        parent = connection.props[2]
        if not isinstance(child, int) or not isinstance(parent, int):
            continue
        prop = as_text(connection.props[3]) if len(connection.props) > 3 else None
        pairs.append((kind, child, parent, prop))
    return pairs


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description="Dump the top-level shape of a binary FBX file.")
    parser.add_argument("fbx", type=Path)
    args = parser.parse_args()
    doc = parse_file(args.fbx)
    print(f"FBX version {doc.version}")
    for top in doc.root.children:
        print(f"{top.name}: {len(top.children)} children")
