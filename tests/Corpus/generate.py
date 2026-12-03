#!/usr/bin/env python3
"""Generates the hand-written minimal PDF corpus in tests/Corpus/.

Run with ``python3 -I generate.py [output-dir]`` (stdlib only, no third-party
packages). Every file is emitted deterministically: cross-reference offsets and
stream lengths are computed, the "random" values the encryption algorithms
need (file identifiers, initialization vectors, salts, file keys) are fixed
constants, so a reviewer can regenerate the corpus and ``git diff`` it.

Each file contains one feature and nothing else. See README.md for the table
of files, the spec clauses they exercise and how they were verified.

Clause references are to ISO 32000-2:2020.
"""

from __future__ import annotations

import hashlib
import hmac
import math
import os
import struct
import sys
import zlib

# ---------------------------------------------------------------------------
# Serialization helpers (clause 7.3 objects, 7.5 file structure)
# ---------------------------------------------------------------------------

LETTER = b"[0 0 612 792]"
A4 = b"[0 0 595 842]"
BINARY_COMMENT = b"%\xe2\xe3\xcf\xd3\n"  # 7.5.2: marks the file as binary


def header(version: str = "1.7", binary: bool = False) -> bytes:
    return b"%PDF-" + version.encode() + b"\n" + (BINARY_COMMENT if binary else b"")


def obj(num: int, body: bytes, gen: int = 0) -> bytes:
    """7.3.10 indirect object."""
    return b"%d %d obj\n%s\nendobj\n" % (num, gen, body)


def stream(dict_entries: bytes, data: bytes, length: int | None = None) -> bytes:
    """7.3.8 stream object. ``length`` overrides the real length (for the broken file)."""
    n = len(data) if length is None else length
    return b"<< " + dict_entries + b" /Length %d >>\nstream\n" % n + data + b"\nendstream"


def catalog(extra: bytes = b"") -> bytes:
    return b"<< /Type /Catalog /Pages 2 0 R" + extra + b" >>"


def pages(kids: list[int] | None = None, count: int | None = None, extra: bytes = b"") -> bytes:
    kids = kids or [3]
    refs = b" ".join(b"%d 0 R" % k for k in kids)
    return b"<< /Type /Pages /Kids [%s] /Count %d%s >>" % (refs, count if count is not None else len(kids), extra)


def page(parent: int = 2, mediabox: bytes | None = LETTER, contents: int | None = None,
         font: int | None = None, resources: bool = True, extra: bytes = b"") -> bytes:
    """7.7.3.3 page object. /Resources is required (Table 31) unless inherited, so an
    empty dictionary is written when the page uses no resources."""
    body = b"<< /Type /Page /Parent %d 0 R" % parent
    if mediabox is not None:
        body += b" /MediaBox " + mediabox
    if contents is not None:
        body += b" /Contents %d 0 R" % contents
    if font is not None:
        body += b" /Resources << /Font << /F1 %d 0 R >> >>" % font
    elif resources:
        body += b" /Resources << >>"
    return body + extra + b" >>"


HELVETICA = b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"


def text_content(text: bytes) -> bytes:
    return b"BT /F1 24 Tf 72 700 Td (" + text + b") Tj ET"


def xref_table(offsets: dict[int, int], size: int, trailer: bytes, delta: int = 0) -> bytes:
    """7.5.4 classic cross-reference table with one subsection covering 0..size-1.

    Objects missing from ``offsets`` are written as free entries. ``delta`` is
    added to every in-use offset (used only by broken-xref-offsets.pdf).
    """
    out = b"xref\n0 %d\n" % size
    out += b"0000000000 65535 f \n"
    for n in range(1, size):
        if n in offsets:
            out += b"%010d 00000 n \n" % (offsets[n] + delta)
        else:
            out += b"0000000000 00000 f \n"
    return out + b"trailer\n" + trailer + b"\n"


class File:
    """Accumulates a PDF file and records the offset of each indirect object."""

    def __init__(self, version: str = "1.7", binary: bool = False) -> None:
        self.buf = bytearray(header(version, binary))
        self.offsets: dict[int, int] = {}

    def add(self, num: int, body: bytes) -> int:
        self.offsets[num] = len(self.buf)
        self.buf += obj(num, body)
        return self.offsets[num]

    def raw(self, data: bytes) -> int:
        start = len(self.buf)
        self.buf += data
        return start

    def pos(self) -> int:
        return len(self.buf)

    def finish_classic(self, trailer: bytes, size: int | None = None, delta: int = 0,
                       startxref_delta: int = 0) -> bytes:
        size = size or max(self.offsets) + 1
        start = self.pos()
        self.raw(xref_table(self.offsets, size, trailer, delta))
        self.raw(b"startxref\n%d\n%%%%EOF\n" % (start + startxref_delta))
        return bytes(self.buf)


def xref_stream_rows(entries: list[tuple[int, int, int]]) -> bytes:
    """7.5.8.3 entries with /W [1 2 1]: (type, field2, field3)."""
    return b"".join(struct.pack(">BHB", t, f2, f3) for t, f2, f3 in entries)


def simple_file(objects: list[tuple[int, bytes]], version: str = "1.7", binary: bool = False,
                trailer_extra: bytes = b"") -> bytes:
    # 7.5.2: a file with binary data (any byte of 128 or more) shall have the binary comment line after its header.
    binary = binary or any(b >= 0x80 for _, body in objects for b in body)
    f = File(version, binary)
    for num, body in objects:
        f.add(num, body)
    size = max(n for n, _ in objects) + 1
    return f.finish_classic(b"<< /Size %d /Root 1 0 R%s >>" % (size, trailer_extra))


def text_file(content: bytes, version: str = "1.7", binary: bool = False) -> bytes:
    """One Helvetica line; ``content`` is the already-serialized stream object body."""
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, font=5)),
        (4, content),
        (5, HELVETICA),
    ], version, binary)


# ---------------------------------------------------------------------------
# Filters (clause 7.4)
# ---------------------------------------------------------------------------

def flate(data: bytes) -> bytes:
    return zlib.compress(data, 9)


def lzw_encode(data: bytes, early_change: int = 1) -> bytes:
    """7.4.4.2 LZW with 9..12-bit codes, clear (256) first, EOD (257) last.

    With EarlyChange = 1 (the default) the code width grows one code early:
    the first 10-bit code is the one emitted after table entry 511 is created.
    """
    out_bits: list[tuple[int, int]] = []  # (code, width)
    table: dict[bytes, int] = {bytes([i]): i for i in range(256)}
    next_code = 258
    width = 9
    out_bits.append((256, width))
    w = b""
    for byte in data:
        wc = w + bytes([byte])
        if wc in table:
            w = wc
            continue
        out_bits.append((table[w], width))
        table[wc] = next_code
        next_code += 1
        if next_code + early_change > (1 << width) and width < 12:
            width += 1
        if next_code + early_change >= 4096:
            out_bits.append((256, width))
            table = {bytes([i]): i for i in range(256)}
            next_code = 258
            width = 9
        w = bytes([byte])
    if w:
        out_bits.append((table[w], width))
    out_bits.append((257, width))
    acc = 0
    nbits = 0
    out = bytearray()
    for code, wd in out_bits:
        acc = (acc << wd) | code
        nbits += wd
        while nbits >= 8:
            out.append((acc >> (nbits - 8)) & 0xFF)
            nbits -= 8
    if nbits:
        out.append((acc << (8 - nbits)) & 0xFF)
    return bytes(out)


def ascii85_encode(data: bytes) -> bytes:
    """7.4.3 ASCII85Decode encoder (no 'z' shortcut), terminated by '~>'."""
    out = bytearray()
    for i in range(0, len(data), 4):
        chunk = data[i:i + 4]
        pad = 4 - len(chunk)
        n = int.from_bytes(chunk + b"\0" * pad, "big")
        digits = []
        for _ in range(5):
            digits.append(n % 85)
            n //= 85
        out += bytes(33 + d for d in reversed(digits))[:5 - pad]
    return bytes(out) + b"~>"


def asciihex_encode(data: bytes) -> bytes:
    """7.4.2 ASCIIHexDecode encoder, terminated by '>'."""
    return data.hex().upper().encode() + b">"


def runlength_encode(data: bytes) -> bytes:
    """7.4.5 RunLengthDecode encoder, terminated by 128 (EOD)."""
    out = bytearray()
    i = 0
    while i < len(data):
        run = 1
        while i + run < len(data) and run < 128 and data[i + run] == data[i]:
            run += 1
        if run >= 2:
            out += bytes([257 - run, data[i]])
            i += run
            continue
        start = i
        while i < len(data) and i - start < 128 and not (i + 1 < len(data) and data[i + 1] == data[i]):
            i += 1
        out += bytes([i - start - 1]) + data[start:i]
    return bytes(out) + b"\x80"


def png_up_predict(rows: list[bytes]) -> bytes:
    """7.4.4.4 PNG 'Up' predictor (filter type 2) applied to every row."""
    out = bytearray()
    prev = bytes(len(rows[0]))
    for row in rows:
        out.append(2)
        out += bytes((row[i] - prev[i]) & 0xFF for i in range(len(row)))
        prev = row
    return bytes(out)


# ---------------------------------------------------------------------------
# Cryptography (clause 7.6): MD5/SHA from hashlib, RC4 and AES implemented here
# ---------------------------------------------------------------------------

def rc4(key: bytes, data: bytes) -> bytes:
    s = list(range(256))
    j = 0
    for i in range(256):
        j = (j + s[i] + key[i % len(key)]) & 0xFF
        s[i], s[j] = s[j], s[i]
    out = bytearray()
    i = j = 0
    for b in data:
        i = (i + 1) & 0xFF
        j = (j + s[i]) & 0xFF
        s[i], s[j] = s[j], s[i]
        out.append(b ^ s[(s[i] + s[j]) & 0xFF])
    return bytes(out)


def _aes_sbox() -> list[int]:
    sbox = [0] * 256
    p = q = 1
    while True:
        p = (p ^ (p << 1) ^ (0x1B if p & 0x80 else 0)) & 0xFF
        q ^= (q << 1) & 0xFF
        q ^= (q << 2) & 0xFF
        q ^= (q << 4) & 0xFF
        q &= 0xFF
        if q & 0x80:
            q ^= 0x09
        rot = lambda x, n: ((x << n) | (x >> (8 - n))) & 0xFF  # noqa: E731
        sbox[p] = q ^ rot(q, 1) ^ rot(q, 2) ^ rot(q, 3) ^ rot(q, 4) ^ 0x63
        if p == 1:
            break
    sbox[0] = 0x63
    return sbox


SBOX = _aes_sbox()


def _xtime(b: int) -> int:
    return ((b << 1) ^ 0x1B) & 0xFF if b & 0x80 else b << 1


def _aes_round_keys(key: bytes) -> list[bytes]:
    nk = len(key) // 4
    nr = nk + 6
    w = [list(key[4 * i:4 * i + 4]) for i in range(nk)]
    rcon = 1
    for i in range(nk, 4 * (nr + 1)):
        t = list(w[i - 1])
        if i % nk == 0:
            t = [SBOX[b] for b in t[1:] + t[:1]]
            t[0] ^= rcon
            rcon = _xtime(rcon)
        elif nk > 6 and i % nk == 4:
            t = [SBOX[b] for b in t]
        w.append([w[i - nk][j] ^ t[j] for j in range(4)])
    return [bytes(b for col in w[4 * r:4 * r + 4] for b in col) for r in range(nr + 1)]


def aes_encrypt_block(round_keys: list[bytes], block: bytes) -> bytes:
    s = [block[i] ^ round_keys[0][i] for i in range(16)]
    nr = len(round_keys) - 1
    for r in range(1, nr + 1):
        s = [SBOX[b] for b in s]
        s = [s[row + 4 * ((col + row) % 4)] for col in range(4) for row in range(4)]
        if r != nr:
            m = []
            for c in range(4):
                a0, a1, a2, a3 = s[4 * c:4 * c + 4]
                m += [
                    _xtime(a0) ^ _xtime(a1) ^ a1 ^ a2 ^ a3,
                    a0 ^ _xtime(a1) ^ _xtime(a2) ^ a2 ^ a3,
                    a0 ^ a1 ^ _xtime(a2) ^ _xtime(a3) ^ a3,
                    _xtime(a0) ^ a0 ^ a1 ^ a2 ^ _xtime(a3),
                ]
            s = m
        s = [s[i] ^ round_keys[r][i] for i in range(16)]
    return bytes(s)


def aes_cbc_encrypt(key: bytes, iv: bytes, data: bytes, pad: bool) -> bytes:
    """AES-CBC; with ``pad`` applies the PKCS#5 padding 7.6.3.1 requires."""
    if pad:
        n = 16 - len(data) % 16
        data += bytes([n]) * n
    assert len(data) % 16 == 0
    rk = _aes_round_keys(key)
    out = bytearray()
    prev = iv
    for i in range(0, len(data), 16):
        prev = aes_encrypt_block(rk, bytes(a ^ b for a, b in zip(data[i:i + 16], prev)))
        out += prev
    return bytes(out)


def aes_ecb_encrypt_block(key: bytes, block: bytes) -> bytes:
    return aes_encrypt_block(_aes_round_keys(key), block)


PASSWORD_PAD = bytes.fromhex(
    "28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A")  # Algorithm 2 step (a)


def pad_password(pw: bytes) -> bytes:
    return (pw + PASSWORD_PAD)[:32]


def legacy_file_key(user_pw: bytes, o_entry: bytes, p: int, id0: bytes, r: int, n: int,
                    encrypt_metadata: bool = True) -> bytes:
    """7.6.4.3.2 Algorithm 2 (R2..R4); ``n`` is the key length in bytes."""
    extra = b"\xff\xff\xff\xff" if r >= 4 and not encrypt_metadata else b""  # step (f)
    h = hashlib.md5(pad_password(user_pw) + o_entry + struct.pack("<I", p & 0xFFFFFFFF) + id0 + extra).digest()
    if r >= 3:
        for _ in range(50):
            h = hashlib.md5(h[:n]).digest()
    return h[:n]


def legacy_o_entry(owner_pw: bytes, user_pw: bytes, r: int, n: int, rehash_first_n: bool = False) -> bytes:
    """7.6.4.4.2 Algorithm 3. ``rehash_first_n`` rehashes only the first n bytes in step (c), as qpdf
    and PDFBox do (the same as the spec for 128-bit keys)."""
    k = hashlib.md5(pad_password(owner_pw or user_pw)).digest()
    if r >= 3:
        for _ in range(50):
            k = hashlib.md5(k[:n] if rehash_first_n else k).digest()
    k = k[:n]
    o = rc4(k, pad_password(user_pw))
    if r >= 3:
        for i in range(1, 20):
            o = rc4(bytes(b ^ i for b in k), o)
    return o


def legacy_u_entry(key: bytes, id0: bytes, r: int) -> bytes:
    """7.6.4.4.3 Algorithm 4 (R2) and 7.6.4.4.4 Algorithm 5 (R3, R4)."""
    if r == 2:
        return rc4(key, PASSWORD_PAD)
    u = rc4(key, hashlib.md5(PASSWORD_PAD + id0).digest())
    for i in range(1, 20):
        u = rc4(bytes(b ^ i for b in key), u)
    return u + bytes(16)  # step (f): 16 bytes of arbitrary padding


def object_key(file_key: bytes, num: int, gen: int, aes: bool) -> bytes:
    """7.6.3.2 Algorithm 1 steps (b)-(d)."""
    salt = struct.pack("<I", num)[:3] + struct.pack("<H", gen) + (b"sAlT" if aes else b"")
    return hashlib.md5(file_key + salt).digest()[:min(len(file_key) + 5, 16)]


def hash_2b(data: bytes, password: bytes, udata: bytes) -> bytes:
    """7.6.4.3.4 Algorithm 2.B (revision 6)."""
    k = hashlib.sha256(data).digest()
    i = 0
    e = b"\0"
    while i < 64 or e[-1] > i - 32:
        k1 = (password + k + udata) * 64
        e = aes_cbc_encrypt(k[:16], k[16:32], k1, pad=False)
        mod = int.from_bytes(e[:16], "big") % 3
        k = (hashlib.sha256, hashlib.sha384, hashlib.sha512)[mod](e).digest()
        i += 1
    return k[:32]


def gcm_encrypt(key: bytes, iv: bytes, data: bytes) -> tuple[bytes, bytes]:
    """NIST SP 800-38D AES-GCM with a 96-bit IV and no AAD (ISO/TS 32003 5.2); returns (ciphertext, tag)."""
    rk = _aes_round_keys(key)
    h = int.from_bytes(aes_encrypt_block(rk, bytes(16)), "big")
    out = bytearray()
    for i in range(0, len(data), 16):
        ks = aes_encrypt_block(rk, iv + (i // 16 + 2).to_bytes(4, "big"))
        out += bytes(a ^ b for a, b in zip(data[i:i + 16], ks))

    def mul(x: int, y: int) -> int:  # GF(2^128), SP 800-38D 6.3 Algorithm 1
        z, v = 0, y
        for bit in range(128):
            if (x >> (127 - bit)) & 1:
                z ^= v
            v = (v >> 1) ^ (0xE1 << 120) if v & 1 else v >> 1
        return z

    y = 0
    for i in range(0, len(out), 16):
        y = mul(y ^ int.from_bytes(bytes(out[i:i + 16]).ljust(16, b"\0"), "big"), h)
    y = mul(y ^ (len(out) * 8), h)  # len(A) = 0 in the high 64 bits
    tag = y ^ int.from_bytes(aes_encrypt_block(rk, iv + b"\0\0\0\1"), "big")
    return bytes(out), tag.to_bytes(16, "big")


def aes_key_wrap(kek: bytes, key: bytes) -> bytes:
    """RFC 3394 2.2.1 key wrap (index-based), the key wrapping ISO/TS 32004 Table 7 uses."""
    rk = _aes_round_keys(kek)
    n = len(key) // 8
    a = bytes.fromhex("A6A6A6A6A6A6A6A6")
    r = [key[8 * i:8 * i + 8] for i in range(n)]
    for j in range(6):
        for i in range(n):
            b = aes_encrypt_block(rk, a + r[i])
            a = (int.from_bytes(b[:8], "big") ^ (n * j + i + 1)).to_bytes(8, "big")
            r[i] = b[8:]
    return a + b"".join(r)


def hkdf_sha256(ikm: bytes, salt: bytes, info: bytes, length: int) -> bytes:
    """RFC 5869 HKDF with SHA-256 (ISO/TS 32004 6.4 pdfMacWrapKdf)."""
    prk = hmac.new(salt, ikm, hashlib.sha256).digest()
    okm, t, i = b"", b"", 1
    while len(okm) < length:
        t = hmac.new(prk, t + info + bytes([i]), hashlib.sha256).digest()
        okm += t
        i += 1
    return okm[:length]


def der(tag: int, content: bytes) -> bytes:
    """ITU-T X.690 DER tag-length-value."""
    n = len(content)
    if n < 0x80:
        return bytes([tag, n]) + content
    length = n.to_bytes((n.bit_length() + 7) // 8, "big")
    return bytes([tag, 0x80 | len(length)]) + length + content


def der_oid(dotted: str) -> bytes:
    arcs = [int(x) for x in dotted.split(".")]
    body = bytearray([40 * arcs[0] + arcs[1]])
    for arc in arcs[2:]:
        chunk = [arc & 0x7F]
        arc >>= 7
        while arc:
            chunk.append(0x80 | (arc & 0x7F))
            arc >>= 7
        body += bytes(reversed(chunk))
    return der(0x06, bytes(body))


def der_seq(*items: bytes) -> bytes:
    return der(0x30, b"".join(items))


def der_set(*items: bytes) -> bytes:
    return der(0x31, b"".join(sorted(items)))  # DER: SET OF sorted by encoding


OID_AUTH_DATA = "1.2.840.113549.1.9.16.1.2"
OID_PDF_MAC_INTEGRITY_INFO = "1.0.32004.1.0"
OID_PDF_MAC_WRAP_KDF = "1.0.32004.1.1"
OID_AES256_WRAP = "2.16.840.1.101.3.4.1.45"
OID_HMAC_SHA256 = "1.2.840.113549.2.9"
OID_SHA256 = "2.16.840.1.101.3.4.2.1"
OID_SHA3_256 = "2.16.840.1.101.3.4.2.8"
OID_CONTENT_TYPE = "1.2.840.113549.1.9.3"
OID_MESSAGE_DIGEST = "1.2.840.113549.1.9.4"
OID_CMS_ALGORITHM_PROTECTION = "1.2.840.113549.1.9.52"


def pdf_mac_token(file_key: bytes, kdf_salt: bytes, mac_key: bytes, data_digest: bytes,
                  digest_oid: str = OID_SHA256, digest=hashlib.sha256) -> bytes:
    """ISO/TS 32004 6.2-6.4: a CMS AuthenticatedData (RFC 5652 9) over PdfMacIntegrityInfo, one
    PasswordRecipientInfo with pdfMacWrapKdf and AES-256 key wrap, HMAC-SHA-256, and the digests of
    Table 8 (SHA-256 unless digest_oid and digest name another)."""
    digest_alg = der_seq(der_oid(digest_oid))
    hmac_alg = der_seq(der_oid(OID_HMAC_SHA256))
    info = der_seq(der(0x02, b"\0"), der(0x04, data_digest))  # version 0, dataDigest
    encap = der_seq(der_oid(OID_PDF_MAC_INTEGRITY_INFO), der(0xA0, der(0x04, info)))
    attrs = sorted([
        der_seq(der_oid(OID_CONTENT_TYPE), der_set(der_oid(OID_PDF_MAC_INTEGRITY_INFO))),
        der_seq(der_oid(OID_MESSAGE_DIGEST), der_set(der(0x04, digest(info).digest()))),
        der_seq(der_oid(OID_CMS_ALGORITHM_PROTECTION),
                der_set(der_seq(digest_alg, der(0xA2, der_oid(OID_HMAC_SHA256))))),  # RFC 6211, macAlgorithm [2]
    ])
    mac = hmac.new(mac_key, der(0x31, b"".join(attrs)), hashlib.sha256).digest()  # RFC 5652 9.2
    kek = hkdf_sha256(file_key, kdf_salt, b"PDFMAC", 32)
    pwri = der(0xA3, der(0x02, b"\0") + der(0xA0, der_oid(OID_PDF_MAC_WRAP_KDF))
               + der_seq(der_oid(OID_AES256_WRAP)) + der(0x04, aes_key_wrap(kek, mac_key)))
    auth_data = der_seq(
        der(0x02, b"\0"),                      # version 0
        der_set(pwri),                          # recipientInfos
        hmac_alg,                               # macAlgorithm
        der(0xA1, der_oid(digest_oid)),         # digestAlgorithm [1]
        encap,                                  # encapContentInfo
        der(0xA2, b"".join(attrs)),             # authAttrs [2]
        der(0x04, mac))                         # mac
    return der_seq(der_oid(OID_AUTH_DATA), der(0xA0, auth_data))


# ---------------------------------------------------------------------------
# Minimal TrueType font program (OpenType spec; PDF clause 9.6.3 / 9.9)
# ---------------------------------------------------------------------------

def _ttf_glyph(contours: list[list[tuple[int, int]]]) -> bytes:
    """A simple glyph with on-curve points only, int16 deltas."""
    if not contours:
        return b""
    pts = [p for c in contours for p in c]
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    out = struct.pack(">hhhhh", len(contours), min(xs), min(ys), max(xs), max(ys))
    end = -1
    for c in contours:
        end += len(c)
        out += struct.pack(">H", end)
    out += struct.pack(">H", 0)  # no instructions
    out += bytes([0x01]) * len(pts)  # flag: on-curve, x and y as int16
    px = py = 0
    for x, _ in pts:
        out += struct.pack(">h", x - px)
        px = x
    for _, y in pts:
        out += struct.pack(">h", y - py)
        py = y
    return out


def _checksum(data: bytes) -> int:
    data += bytes((-len(data)) % 4)
    return sum(struct.unpack(">%dI" % (len(data) // 4), data)) & 0xFFFFFFFF


def minimal_truetype(keep: list[int] | None = None) -> tuple[bytes, dict[int, int]]:
    """Builds a TrueType font with .notdef, 'H' and 'I' drawn from rectangles.

    Returns the font program and a map of character code to advance width
    (1000 units per em). Only the tables FreeType, Windows and macOS need to
    load a bare TrueType are present: head, hhea, maxp, OS/2, hmtx, cmap, loca,
    glyf, name, post. With ``keep`` (glyph ids, .notdef first), a subset as a
    CIDFontType2 embeds it (9.9.2): only those glyphs, renumbered in that order,
    and no cmap (9.7.4.2).
    """
    upem = 1000
    glyphs = [
        [],  # .notdef
        [[(100, 0), (100, 700), (300, 700), (300, 400), (500, 400), (500, 700),  # H
          (700, 700), (700, 0), (500, 0), (500, 300), (300, 300), (300, 0)]],
        [[(100, 0), (100, 700), (300, 700), (300, 0)]],  # I
    ]
    advances = [500, 800, 400]
    chars = {0x48: 1, 0x49: 2}
    if keep is not None:
        glyphs = [glyphs[g] for g in keep]
        advances = [advances[g] for g in keep]
        chars = {c: keep.index(g) for c, g in chars.items() if g in keep}

    glyf = bytearray()
    loca = []
    for g in glyphs:
        loca.append(len(glyf))
        data = _ttf_glyph(g)
        glyf += data + bytes((-len(data)) % 4)
    loca.append(len(glyf))
    loca_tbl = b"".join(struct.pack(">H", o // 2) for o in loca)

    hmtx = b"".join(struct.pack(">Hh", adv, 100 if i else 0) for i, adv in enumerate(advances))

    head = struct.pack(">IIIIHHqqhhhhHHhhh",
                       0x00010000, 0x00010000, 0, 0x5F0F3CF5, 0x000B, upem, 0, 0,
                       0, 0, 700, 700, 0, 8, 2, 0, 0)
    hhea = struct.pack(">IhhhHhhhhhhhhhhhH",
                       0x00010000, 800, -200, 0, max(advances), 0, 0, 700, 1, 0, 0, 0, 0, 0, 0, 0, len(glyphs))
    maxp = struct.pack(">IHHHHHHHHHHHHHH", 0x00010000, len(glyphs), 12, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0)
    os2 = struct.pack(">HhHHH" + "h" * 11, 3, 500, 400, 5, 0, 500, 300, 0, 0, 500, 300, 0, 0, 50, 300, 0)
    os2 += bytes(10)  # panose
    os2 += struct.pack(">IIII", 1, 0, 0, 0)  # ulUnicodeRange1..4: Basic Latin
    os2 += b"BRDS"  # achVendID
    os2 += struct.pack(">HHHhhhHHIIhhHHH", 0x0040, 0x48, 0x49, 800, -200, 0, 800, 200, 1, 0, 500, 700, 0, 0, 0)
    assert len(os2) == 96

    # cmap: one (3,1) format 4 subtable with a single segment for H..I.
    segs = [(0x48, 0x49, (1 - 0x48) & 0xFFFF), (0xFFFF, 0xFFFF, 1)]
    seg_x2 = len(segs) * 2
    sub = struct.pack(">HHHHHHH", 4, 16 + 8 * len(segs), 0, seg_x2, 4, 1, 0)
    sub += b"".join(struct.pack(">H", e) for _, e, _ in segs) + b"\0\0"
    sub += b"".join(struct.pack(">H", s) for s, _, _ in segs)
    sub += b"".join(struct.pack(">H", d) for _, _, d in segs)
    sub += b"\0\0" * len(segs)
    cmap = struct.pack(">HHHHI", 0, 1, 3, 1, 12) + sub

    names = [(1, "Broadside Minimal"), (2, "Regular"), (4, "Broadside Minimal"), (6, "BroadsideMinimal")]
    name_data = b""
    recs = b""
    for nid, text in names:
        enc = text.encode("utf-16-be")
        recs += struct.pack(">HHHHHH", 3, 1, 0x409, nid, len(enc), len(name_data))
        name_data += enc
    name = struct.pack(">HHH", 0, len(names), 6 + 12 * len(names)) + recs + name_data

    post = struct.pack(">IiHHIIIII", 0x00030000, 0, 0, 0, 0, 0, 0, 0, 0)

    tables = {b"OS/2": os2, b"cmap": cmap, b"glyf": bytes(glyf), b"head": head, b"hhea": hhea,
              b"hmtx": hmtx, b"loca": loca_tbl, b"maxp": maxp, b"name": name, b"post": post}
    if keep is not None:
        del tables[b"cmap"]
    tags = sorted(tables)
    n = len(tags)
    es = n.bit_length() - 1
    sr = (1 << es) * 16
    font = bytearray(struct.pack(">IHHHH", 0x00010000, n, sr, es, n * 16 - sr))
    offset = 12 + 16 * n
    body = bytearray()
    for tag in tags:
        data = tables[tag]
        font += tag + struct.pack(">III", _checksum(data), offset + len(body), len(data))
        body += data + bytes((-len(data)) % 4)
    font += body
    head_off = offset + sum(len(tables[t]) + (-len(tables[t])) % 4 for t in tags if t < b"head")
    adj = (0xB1B0AFBA - _checksum(bytes(font))) & 0xFFFFFFFF
    font[head_off + 8:head_off + 12] = struct.pack(">I", adj)
    return bytes(font), {c: advances[g] for c, g in chars.items()}


# The standard Macintosh glyph order of the 'post' table (Apple TrueType Reference Manual, "The 'post' table").
MAC_STANDARD_NAMES = (
    ".notdef .null nonmarkingreturn space exclam quotedbl numbersign dollar percent ampersand quotesingle parenleft "
    "parenright asterisk plus comma hyphen period slash zero one two three four five six seven eight nine colon "
    "semicolon less equal greater question at A B C D E F G H I J K L M N O P Q R S T U V W X Y Z bracketleft "
    "backslash bracketright asciicircum underscore grave a b c d e f g h i j k l m n o p q r s t u v w x y z "
    "braceleft bar braceright asciitilde Adieresis Aring Ccedilla Eacute Ntilde Odieresis Udieresis aacute agrave "
    "acircumflex adieresis atilde aring ccedilla eacute egrave ecircumflex edieresis iacute igrave icircumflex "
    "idieresis ntilde oacute ograve ocircumflex odieresis otilde uacute ugrave ucircumflex udieresis dagger degree "
    "cent sterling section bullet paragraph germandbls registered copyright trademark acute dieresis notequal AE "
    "Oslash infinity plusminus lessequal greaterequal yen mu partialdiff summation product pi integral ordfeminine "
    "ordmasculine Omega ae oslash questiondown exclamdown logicalnot radical florin approxequal Delta guillemotleft "
    "guillemotright ellipsis nonbreakingspace Agrave Atilde Otilde OE oe endash emdash quotedblleft quotedblright "
    "quoteleft quoteright divide lozenge ydieresis Ydieresis fraction currency guilsinglleft guilsinglright fi fl "
    "daggerdbl periodcentered quotesinglbase quotedblbase perthousand Acircumflex Ecircumflex Aacute Edieresis Egrave "
    "Iacute Icircumflex Idieresis Igrave Oacute Ocircumflex apple Ograve Uacute Ucircumflex Ugrave dotlessi "
    "circumflex tilde macron breve dotaccent ring cedilla hungarumlaut ogonek caron Lslash lslash Scaron scaron "
    "Zcaron zcaron brokenbar Eth eth Yacute yacute Thorn thorn minus multiply onesuperior twosuperior threesuperior "
    "onehalf onequarter threequarters franc Gbreve gbreve Idotaccent Scedilla scedilla Cacute cacute Ccaron ccaron "
    "dcroat").split()
assert len(MAC_STANDARD_NAMES) == 258

# Composite glyph component flags (OpenType 'glyf' table).
ARG_WORDS, ARGS_XY, HAVE_SCALE, MORE_COMPONENTS = 0x0001, 0x0002, 0x0008, 0x0020
HAVE_X_AND_Y_SCALE, HAVE_TWO_BY_TWO, HAVE_INSTRUCTIONS, USE_MY_METRICS = 0x0040, 0x0080, 0x0100, 0x0200
SCALED_OFFSET, UNSCALED_OFFSET = 0x0800, 0x1000


def f2dot14(value: float) -> bytes:
    return struct.pack(">h", round(value * 16384))


class TtfGlyph:
    """A glyph of a synthesized TrueType font: simple (points with on-curve flags) or composite (component records)."""

    def __init__(self, contours=None, components=None, instructions: bytes = b""):
        self.contours = contours or []      # [[(x, y, on_curve), ...], ...]
        self.components = components or []  # [(flags, glyph, arg1, arg2, transform), ...]
        self.instructions = instructions


def _f2(data: bytes) -> list[float]:
    return [v / 16384 for v in struct.unpack(">%dh" % (len(data) // 2), data)]


def _glyph_points(glyphs: list[TtfGlyph], gid: int) -> list[tuple[float, float]]:
    """The points of a glyph with composites applied (only to compute the header bounding boxes)."""
    g = glyphs[gid]
    if not g.components:
        return [(x, y) for c in g.contours for x, y, _ in c]
    points: list[tuple[float, float]] = []
    for flags, child, a1, a2, transform in g.components:
        pts = _glyph_points(glyphs, child)
        m = [1.0, 0.0, 0.0, 1.0]  # xscale, scale01, scale10, yscale
        if flags & HAVE_SCALE:
            s = _f2(transform)[0]
            m = [s, 0.0, 0.0, s]
        elif flags & HAVE_X_AND_Y_SCALE:
            sx, sy = _f2(transform)
            m = [sx, 0.0, 0.0, sy]
        elif flags & HAVE_TWO_BY_TWO:
            m = _f2(transform)
        pts = [(m[0] * x + m[2] * y, m[1] * x + m[3] * y) for x, y in pts]
        if flags & ARGS_XY:
            dx, dy = a1, a2
            if transform and flags & SCALED_OFFSET and not flags & UNSCALED_OFFSET:
                dx, dy = dx * (m[0] ** 2 + m[2] ** 2) ** 0.5, dy * (m[3] ** 2 + m[1] ** 2) ** 0.5
        else:
            dx, dy = points[a1][0] - pts[a2][0], points[a1][1] - pts[a2][1]
        points += [(x + dx, y + dy) for x, y in pts]
    return points


def _glyph_bbox(glyphs: list[TtfGlyph], gid: int) -> tuple[int, int, int, int]:
    pts = _glyph_points(glyphs, gid)
    if not pts:
        return (0, 0, 0, 0)
    xs, ys = [p[0] for p in pts], [p[1] for p in pts]
    return (int(min(xs)), int(min(ys)), int(max(xs)), int(max(ys)))


def _encode_glyph(glyphs: list[TtfGlyph], gid: int) -> bytes:
    """Encodes a glyph description: simple glyphs with short and same coordinates and repeated flags where they fit."""
    g = glyphs[gid]
    if not g.contours and not g.components:
        return b""
    bbox = _glyph_bbox(glyphs, gid)
    if g.components:
        out = struct.pack(">hhhhh", -1, *bbox)
        for i, (flags, child, a1, a2, transform) in enumerate(g.components):
            last = i == len(g.components) - 1
            flags |= 0 if last else MORE_COMPONENTS
            if last and g.instructions:
                flags |= HAVE_INSTRUCTIONS
            out += struct.pack(">HH", flags, child)
            fmt = (">hh" if flags & ARGS_XY else ">HH") if flags & ARG_WORDS else (">bb" if flags & ARGS_XY else ">BB")
            out += struct.pack(fmt, a1, a2) + transform
        if g.instructions:
            out += struct.pack(">H", len(g.instructions)) + g.instructions
        return out
    pts = [p for c in g.contours for p in c]
    out = struct.pack(">hhhhh", len(g.contours), *bbox)
    end = -1
    for c in g.contours:
        end += len(c)
        out += struct.pack(">H", end)
    out += struct.pack(">H", len(g.instructions)) + g.instructions
    flags, xs, ys = [], b"", b""
    px = py = 0
    for x, y, on in pts:
        dx, dy = x - px, y - py
        px, py = x, y
        f = 0x01 if on else 0x00
        if dx == 0:
            f |= 0x10
        elif -255 <= dx <= 255:
            f |= 0x02 | (0x10 if dx > 0 else 0)
            xs += bytes([abs(dx)])
        else:
            xs += struct.pack(">h", dx)
        if dy == 0:
            f |= 0x20
        elif -255 <= dy <= 255:
            f |= 0x04 | (0x20 if dy > 0 else 0)
            ys += bytes([abs(dy)])
        else:
            ys += struct.pack(">h", dy)
        flags.append(f)
    packed = b""
    i = 0
    while i < len(flags):  # a run of equal flags is written once with REPEAT (0x08) and a count
        run = 1
        while i + run < len(flags) and flags[i + run] == flags[i] and run < 256:
            run += 1
        packed += bytes([flags[i] | 0x08, run - 1]) if run > 1 else bytes([flags[i]])
        i += run
    return out + packed + xs + ys


def cmap_format0(mapping: dict[int, int]) -> bytes:
    return struct.pack(">HHH", 0, 262, 0) + bytes(mapping.get(c, 0) for c in range(256))


def cmap_format4(segments: list[tuple[int, int, int, list[int] | None]]) -> bytes:
    """Segments (start, end, idDelta, glyph ids or None); glyph ids go through idRangeOffset into glyphIdArray."""
    segments = segments + [(0xFFFF, 0xFFFF, 1, None)]
    n = len(segments)
    ends = b"".join(struct.pack(">H", e) for _, e, _, _ in segments)
    starts = b"".join(struct.pack(">H", s) for s, _, _, _ in segments)
    deltas = b"".join(struct.pack(">H", d & 0xFFFF) for _, _, d, _ in segments)
    offsets, array = b"", b""
    for i, (_, _, _, ids) in enumerate(segments):
        if ids is None:
            offsets += struct.pack(">H", 0)
        else:
            offsets += struct.pack(">H", 2 * (n - i) + len(array))
            array += b"".join(struct.pack(">H", g) for g in ids)
    es = n.bit_length() - 1
    body = struct.pack(">HHHH", 2 * n, 2 * (1 << es), es, 2 * n - 2 * (1 << es)) + ends + b"\0\0" + starts + deltas + offsets + array
    return struct.pack(">HHH", 4, 6 + len(body), 0) + body


def cmap_format6(first: int, ids: list[int]) -> bytes:
    return struct.pack(">HHHHH", 6, 10 + 2 * len(ids), 0, first, len(ids)) + b"".join(struct.pack(">H", g) for g in ids)


def cmap_format12(groups: list[tuple[int, int, int]]) -> bytes:
    body = b"".join(struct.pack(">III", s, e, g) for s, e, g in groups)
    return struct.pack(">HHIII", 12, 0, 16 + len(body), 0, len(groups)) + body


def cmap_table(subtables: list[tuple[int, int, bytes]]) -> bytes:
    subtables = sorted(subtables, key=lambda t: (t[0], t[1]))
    out = struct.pack(">HH", 0, len(subtables))
    offset = 4 + 8 * len(subtables)
    data = b""
    for platform, encoding, sub in subtables:
        out += struct.pack(">HHI", platform, encoding, offset + len(data))
        data += sub
    return out + data


def post_table(version: int, names: list[str] | None = None) -> bytes:
    """'post' version 0x00010000, 0x00020000 (names: index into the standard order or Pascal strings) or 0x00030000."""
    out = struct.pack(">IiHHIIIII", version, 0, 0, 0, 0, 0, 0, 0, 0)
    if version == 0x00020000:
        indexes, strings = [], b""
        custom: list[str] = []
        for name in names or []:
            if name in MAC_STANDARD_NAMES:
                indexes.append(MAC_STANDARD_NAMES.index(name))
            else:
                indexes.append(258 + len(custom))
                custom.append(name)
                strings += bytes([len(name)]) + name.encode("ascii")
        out += struct.pack(">H", len(indexes)) + b"".join(struct.pack(">H", i) for i in indexes) + strings
    return out


def ttf_font(glyphs: list[TtfGlyph], metrics: list[tuple[int, int]], n_hmetrics: int, cmap: bytes, post: bytes,
             ps_name: str, long_loca: bool = False, pad: bool = True) -> bytes:
    """A TrueType program from glyphs, (advance, lsb) per glyph (advances past n_hmetrics are dropped), cmap and post.

    Tables: head, hhea, maxp, hmtx, loca, glyf, cmap, name, post (the ones ISO 32000-2 Table 124 and 9.9 require, plus
    name and post). Glyphs are padded to 4 bytes unless ``pad`` is false (long loca permits odd offsets)."""
    upem = 1000
    glyf = bytearray()
    loca = []
    for gid in range(len(glyphs)):
        loca.append(len(glyf))
        data = _encode_glyph(glyphs, gid)
        glyf += data + (bytes((-len(data)) % 4) if pad else b"")
    loca.append(len(glyf))
    loca_tbl = b"".join(struct.pack(">I", o) if long_loca else struct.pack(">H", o // 2) for o in loca)
    boxes = [_glyph_bbox(glyphs, g) for g in range(len(glyphs)) if glyphs[g].contours or glyphs[g].components]
    bbox = (min(b[0] for b in boxes), min(b[1] for b in boxes), max(b[2] for b in boxes), max(b[3] for b in boxes))
    hmtx = b"".join(struct.pack(">Hh", a, l) for a, l in metrics[:n_hmetrics])
    hmtx += b"".join(struct.pack(">h", l) for _, l in metrics[n_hmetrics:])
    head = struct.pack(">IIIIHHqqhhhhHHhhh", 0x00010000, 0x00010000, 0, 0x5F0F3CF5, 0x000B, upem, 0, 0,
                       *bbox, 0, 8, 2, 1 if long_loca else 0, 0)
    hhea = struct.pack(">IhhhHhhhhhhhhhhhH", 0x00010000, 800, -200, 0, max(a for a, _ in metrics), 0, 0, bbox[2],
                       1, 0, 0, 0, 0, 0, 0, 0, n_hmetrics)
    maxp = struct.pack(">IHHHHHHHHHHHHHH", 0x00010000, len(glyphs), 64, 4, 64, 4, 2, 0, 0, 0, 0, 0, 0, 4, 2)
    names = [(1, ps_name), (2, "Regular"), (4, ps_name), (6, ps_name)]
    name_data, recs = b"", b""
    for nid, text in names:
        enc = text.encode("utf-16-be")
        recs += struct.pack(">HHHHHH", 3, 1, 0x409, nid, len(enc), len(name_data))
        name_data += enc
    name = struct.pack(">HHH", 0, len(names), 6 + 12 * len(names)) + recs + name_data
    tables = {b"cmap": cmap, b"glyf": bytes(glyf), b"head": head, b"hhea": hhea, b"hmtx": hmtx, b"loca": loca_tbl,
              b"maxp": maxp, b"name": name, b"post": post}
    tags = sorted(tables)
    n = len(tags)
    es = n.bit_length() - 1
    sr = (1 << es) * 16
    font = bytearray(struct.pack(">IHHHH", 0x00010000, n, sr, es, n * 16 - sr))
    offset = 12 + 16 * n
    body = bytearray()
    head_off = 0
    for tag in tags:
        data = tables[tag]
        if tag == b"head":
            head_off = offset + len(body)
        font += tag + struct.pack(">III", _checksum(data), offset + len(body), len(data))
        body += data + bytes((-len(data)) % 4)
    font += body
    adj = (0xB1B0AFBA - _checksum(bytes(font))) & 0xFFFFFFFF
    font[head_off + 8:head_off + 12] = struct.pack(">I", adj)
    return bytes(font)


def ttf_rect(x0: int, y0: int, x1: int, y1: int) -> TtfGlyph:
    return TtfGlyph([[(x0, y0, True), (x0, y1, True), (x1, y1, True), (x1, y0, True)]])


# ---------------------------------------------------------------------------
# Minimal CFF font program (Adobe TN 5176 CFF, TN 5177 Type 2 charstrings; PDF clause 9.9)
# ---------------------------------------------------------------------------

T2_OPERATORS = {
    "hstem": [1], "vstem": [3], "vmoveto": [4], "rlineto": [5], "hlineto": [6], "vlineto": [7], "rrcurveto": [8],
    "callsubr": [10], "return": [11], "endchar": [14], "hstemhm": [18], "hintmask": [19], "cntrmask": [20],
    "rmoveto": [21], "hmoveto": [22], "vstemhm": [23], "rcurveline": [24], "rlinecurve": [25], "vvcurveto": [26],
    "hhcurveto": [27], "callgsubr": [29], "vhcurveto": [30], "hvcurveto": [31],
    "div": [12, 12], "flex": [12, 35], "hflex": [12, 34], "hflex1": [12, 36], "flex1": [12, 37],
}

# The standard strings (TN 5176 Appendix A) the corpus fonts use; other names go to the String INDEX.
CFF_STANDARD_SIDS = {".notdef": 0, "space": 1, "A": 34, "H": 41, "I": 42, "O": 48, "S": 52, "acute": 125, "Aacute": 171}


def t2_number(value: int) -> bytes:
    """TN 5177 Table 1: integers in the shortest form (32-246, 247-254 two-byte, 28 three-byte)."""
    if -107 <= value <= 107:
        return bytes([value + 139])
    if 108 <= value <= 1131:
        return bytes([((value - 108) >> 8) + 247, (value - 108) & 0xFF])
    if -1131 <= value <= -108:
        return bytes([((-value - 108) >> 8) + 251, (-value - 108) & 0xFF])
    return b"\x1c" + struct.pack(">h", value)


def t2(*tokens) -> bytes:
    """A Type 2 charstring: ints are operands, strings operator names, bytes raw (hint masks)."""
    out = b""
    for token in tokens:
        if isinstance(token, int):
            out += t2_number(token)
        elif isinstance(token, str):
            out += bytes(T2_OPERATORS[token])
        else:
            out += token
    return out


def cff_index(items: list[bytes]) -> bytes:
    """TN 5176 section 5 Table 7: count, offSize from the largest offset, 1-based offsets, data."""
    if not items:
        return b"\x00\x00"
    total = sum(len(i) for i in items) + 1
    off_size = 1 if total < 0x100 else 2 if total < 0x10000 else 3 if total < 0x1000000 else 4
    out = struct.pack(">HB", len(items), off_size)
    offset = 1
    for i in range(len(items) + 1):
        out += offset.to_bytes(off_size, "big")
        if i < len(items):
            offset += len(items[i])
    return out + b"".join(items)


def cff_dict_int(value: int) -> bytes:
    """TN 5176 Table 3, in the 5-byte form (operator 29) so every offset has a fixed size."""
    return b"\x1d" + struct.pack(">i", value)


def cff_font(name: bytes, glyphs: list[tuple[str, bytes]], encoding: bytes, local_subrs: list[bytes],
             global_subrs: list[bytes], default_width: int, nominal_width: int) -> bytes:
    """A one-font CFF program: header, Name, Top DICT, String and Global Subr INDEXes, a format 0 charset, the
    given custom encoding, CharStrings, Private DICT (defaultWidthX, nominalWidthX, Subrs) and local Subrs."""
    strings: list[bytes] = []

    def sid(glyph: str) -> int:
        if glyph in CFF_STANDARD_SIDS:
            return CFF_STANDARD_SIDS[glyph]
        if glyph.encode() not in strings:
            strings.append(glyph.encode())
        return 391 + strings.index(glyph.encode())

    charset = b"\x00" + b"".join(struct.pack(">H", sid(g)) for g, _ in glyphs[1:])
    char_strings = cff_index([cs for _, cs in glyphs])
    subrs = cff_index(local_subrs) if local_subrs else b""
    private = cff_dict_int(default_width) + b"\x14" + cff_dict_int(nominal_width) + b"\x15"
    if local_subrs:
        private += cff_dict_int(len(private) + 6) + b"\x13"  # Subrs, relative to the Private DICT (TN 5176 p.25)

    def top(charset_off: int, encoding_off: int, char_strings_off: int, private_off: int) -> bytes:
        return (cff_dict_int(charset_off) + b"\x0f" + cff_dict_int(encoding_off) + b"\x10"
                + cff_dict_int(char_strings_off) + b"\x11" + cff_dict_int(len(private)) + cff_dict_int(private_off) + b"\x12")

    head = b"\x01\x00\x04\x04" + cff_index([name])
    top_len = len(cff_index([top(0, 0, 0, 0)]))
    body = cff_index(strings) + cff_index(global_subrs)
    charset_off = len(head) + top_len + len(body)
    encoding_off = charset_off + len(charset)
    char_strings_off = encoding_off + len(encoding)
    private_off = char_strings_off + len(char_strings)
    top_dict = cff_index([top(charset_off, encoding_off, char_strings_off, private_off)])
    assert len(top_dict) == top_len
    return head + top_dict + body + charset + encoding + char_strings + private + subrs


def minimal_cff() -> tuple[bytes, list[tuple[str, int, int]]]:
    """A CFF font (TN 5176) with Type 2 charstrings (TN 5177) covering lines, curves, hints, subroutines, flex,
    an arithmetic operand, an accented character and both width forms. Returns the program and, per glyph after
    .notdef, (name, code in the custom encoding, advance). nominalWidthX 500, defaultWidthX 600.

    Outlines, in glyph space (1000 units per em):
      H      M 100,0 L 100,700 L 300,700 L 300,400 L 500,400 L 500,700 L 700,700 L 700,0 L 500,0 L 500,300
             L 300,300 L 300,0 Z  (vlineto, hlineto, rlineto; hstemhm, vstemhm, hintmask; width 500 + 300)
      I      M 100,0 L 100,700 L 300,700 L 300,0 Z M 50,0 L 350,0 L 350,50 L 50,50 Z  (body in local subr 0,
             serif in global subr 0, both called with the bias 107; default width)
      O      M 400,0 C 550,0 650,200 650,400 C 650,600 550,800 400,800 C 250,800 150,600 150,400
             C 150,200 250,0 400,0 Z  (hvcurveto, vhcurveto, rrcurveto; width 500 + 200)
      A      M 0,0 L 300,700 L 600,0 Z
      acute  M 0,0 L 100,100 L 150,50 Z  (width 500 - 300)
      Aacute A, then acute moved by (150, 750): endchar with adx ady bchar achar (StandardEncoding 65 and 194)
      S      M 0,300 C 100,350 200,400 300,400 C 400,400 500,350 600,300 L 600,0 L 0,0 Z  (rmoveto dy = 600 2 div,
             flex)
    Custom encoding format 1 (0x80: with a supplement): ranges H I (0x48-0x49), O (0x4F), A (0x41), acute (0xC2),
    Aacute (0xC1), S (0x53); the supplement also encodes A at 0x61 (TN 5176 section 12, Table 14)."""
    glyphs = [
        (".notdef", t2("endchar")),
        ("H", t2(300, 0, 50, 650, 50, "hstemhm", 100, 200, 400, 200, "vstemhm", "hintmask", b"\xf0",
                 100, 0, "rmoveto", 700, 200, -300, "vlineto", 200, 300, 200, "hlineto", 0, -700, -200, 0, "rlineto",
                 300, -200, -300, "vlineto", "endchar")),
        ("I", t2(-107, "callsubr", -107, "callgsubr", "endchar")),
        ("O", t2(200, 400, 0, "rmoveto", 150, 100, 200, 200, "hvcurveto", 200, -100, 200, -150, "vhcurveto",
                 -150, 0, -100, -200, 0, -200, "rrcurveto", -200, 100, -200, 150, "vhcurveto", "endchar")),
        ("A", t2(0, 0, "rmoveto", 300, 700, 300, -700, "rlineto", "endchar")),
        ("acute", t2(-300, 0, 0, "rmoveto", 100, 100, 50, -50, "rlineto", "endchar")),
        ("Aacute", t2(150, 750, 65, 194, "endchar")),
        ("S", t2(0, 600, 2, "div", "rmoveto", 100, 50, 100, 50, 100, 0, 100, 0, 100, -50, 100, -50, 50, "flex",
                 -300, "vlineto", -600, "hlineto", "endchar")),
    ]
    local_subrs = [t2(100, 0, "rmoveto", 700, 200, -700, "vlineto", "return")]
    global_subrs = [t2(-250, 0, "rmoveto", 300, 50, -300, "hlineto", "return")]
    ranges = [(0x48, 1), (0x4F, 0), (0x41, 0), (0xC2, 0), (0xC1, 0), (0x53, 0)]
    encoding = bytes([0x81, len(ranges)]) + b"".join(bytes(r) for r in ranges)
    encoding += bytes([1, 0x61]) + struct.pack(">H", CFF_STANDARD_SIDS["A"])
    font = cff_font(b"BroadsideCff", glyphs, encoding, local_subrs, global_subrs, 600, 500)
    advances = {"H": 800, "I": 600, "O": 700, "A": 600, "acute": 200, "Aacute": 600, "S": 600}
    codes = {"H": 0x48, "I": 0x49, "O": 0x4F, "A": 0x41, "acute": 0xC2, "Aacute": 0xC1, "S": 0x53}
    return font, [(g, codes[g], advances[g]) for g, _ in glyphs[1:]]


def sfnt(version: int, tables: dict[bytes, bytes]) -> bytes:
    """An sfnt file (OpenType "Organization of an OpenType font"): sorted table directory with checksums, tables
    padded to 4 bytes, head.checkSumAdjustment set."""
    tags = sorted(tables)
    n = len(tags)
    es = n.bit_length() - 1
    sr = (1 << es) * 16
    font = bytearray(struct.pack(">IHHHH", version, n, sr, es, n * 16 - sr))
    offset = 12 + 16 * n
    body = bytearray()
    head_off = None
    for tag in tags:
        data = tables[tag]
        if tag == b"head":
            head_off = offset + len(body)
        font += tag + struct.pack(">III", _checksum(data), offset + len(body), len(data))
        body += data + bytes((-len(data)) % 4)
    font += body
    if head_off is not None:
        adj = (0xB1B0AFBA - _checksum(bytes(font))) & 0xFFFFFFFF
        font[head_off + 8:head_off + 12] = struct.pack(">I", adj)
    return bytes(font)


def minimal_otf_cff() -> bytes:
    """minimal_cff() wrapped in an OpenType font (OTTO) with the tables an OpenType CFF font has: CFF, cmap ((3,1)
    format 4 consistent with the charset), head, hhea, hmtx, maxp 0.5, name, OS/2, post 3.0."""
    cff, glyphs = minimal_cff()
    unicode = {"H": 0x48, "I": 0x49, "O": 0x4F, "A": 0x41, "acute": 0xB4, "Aacute": 0xC1, "S": 0x53}
    gid = {g: i + 1 for i, (g, _, _) in enumerate(glyphs)}
    segments = sorted((unicode[g], gid[g]) for g in unicode)
    cmap = cmap_table([(3, 1, cmap_format4([(u, u, (g - u) & 0xFFFF, None) for u, g in segments]))])
    advances = [600] + [adv for _, _, adv in glyphs]
    head = struct.pack(">IIIIHHqqhhhhHHhhh", 0x00010000, 0x00010000, 0, 0x5F0F3CF5, 0x000B, 1000, 0, 0,
                       0, 0, 700, 850, 0, 8, 2, 0, 0)
    hhea = struct.pack(">IhhhHhhhhhhhhhhhH", 0x00010000, 800, -200, 0, max(advances), 0, 0, 700, 1, 0, 0, 0, 0,
                       0, 0, 0, len(advances))
    hmtx = b"".join(struct.pack(">Hh", a, 0) for a in advances)
    maxp = struct.pack(">IH", 0x00005000, len(advances))
    names = [(1, "Broadside Cff"), (2, "Regular"), (4, "Broadside Cff"), (6, "BroadsideCff")]
    name_data, recs = b"", b""
    for nid, text in names:
        enc = text.encode("utf-16-be")
        recs += struct.pack(">HHHHHH", 3, 1, 0x409, nid, len(enc), len(name_data))
        name_data += enc
    name = struct.pack(">HHH", 0, len(names), 6 + 12 * len(names)) + recs + name_data
    os2 = struct.pack(">HhHHH" + "h" * 11, 3, 600, 400, 5, 0, 500, 300, 0, 0, 500, 300, 0, 0, 50, 300, 0)
    os2 += bytes(10) + struct.pack(">IIII", 1, 0, 0, 0) + b"BRDS"
    os2 += struct.pack(">HHHhhhHHIIhhHHH", 0x0040, 0x41, 0xC1, 800, -200, 0, 850, 200, 1, 0, 500, 700, 0, 0, 0)
    assert len(os2) == 96
    post = struct.pack(">IiHHIIIII", 0x00030000, 0, 0, 0, 0, 0, 0, 0, 0)
    return sfnt(0x4F54544F, {b"CFF ": cff, b"cmap": cmap, b"head": head, b"hhea": hhea, b"hmtx": hmtx,
                             b"maxp": maxp, b"name": name, b"OS/2": os2, b"post": post})


# ---------------------------------------------------------------------------
# The corpus
# ---------------------------------------------------------------------------

def file_id(name: str) -> bytes:
    return hashlib.md5(b"broadside-corpus:" + name.encode()).digest()


def fixed_bytes(label: str, n: int) -> bytes:
    """Deterministic stand-in for the random bytes the spec asks for."""
    out = b""
    i = 0
    while len(out) < n:
        out += hashlib.sha256(b"broadside-corpus:%s:%d" % (label.encode(), i)).digest()
        i += 1
    return out[:n]


def gen_empty_page() -> bytes:
    return simple_file([(1, catalog()), (2, pages()), (3, page())])


def gen_pdf20_header() -> bytes:
    """7.5.2 header and 7.7.2 Table 29 Version; 7.5.5 Table 15: a PDF 2.0 trailer shall carry ID."""
    id0 = file_id("pdf20-header").hex().encode()
    return simple_file([(1, catalog(b" /Version /2.0")), (2, pages()), (3, page())], version="2.0",
                       trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_text_standard14() -> bytes:
    return text_file(stream(b"", text_content(b"Hello, Broadside")))


def gen_text_truetype_embedded() -> bytes:
    font, widths = minimal_truetype()
    first, last = min(widths), max(widths)
    w = b" ".join(b"%d" % widths[c] for c in range(first, last + 1))
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, font=5)),
        (4, stream(b"", text_content(b"HI"))),
        (5, b"<< /Type /Font /Subtype /TrueType /BaseFont /BroadsideMinimal /FirstChar %d /LastChar %d "
            b"/Widths [%s] /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R >>" % (first, last, w)),
        (6, b"<< /Type /FontDescriptor /FontName /BroadsideMinimal /Flags 32 /FontBBox [0 0 700 700] "
            b"/ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile2 7 0 R >>"),
        (7, stream(b"/Length1 %d" % len(font), font)),
    ], binary=True)


def gen_text_render_modes() -> bytes:
    """9.3.6 text rendering modes (Table 104) with the embedded font of text-truetype-embedded.pdf; 8.5.4 clipping.

    Page 1, modes 0-3 at 48 pt: four lines of HI, from the top: mode 0 filled with the blue nonstroking colour, mode 1 stroked with
    the red stroking colour (8.4.3: 4-unit lines, round joins), mode 2 filled then stroked, mode 3 invisible followed by an I in
    mode 0 that starts where the invisible text's advance (9.4.4) left the pen.

    Pages 2-5, the clipping modes 4-7 at 120 pt: one HI from (30, 100) painted as the mode says (4 fill, 5 stroke, 6 fill then
    stroke, 7 neither), then a 6 x 6 green and yellow checkerboard image over the whole page, which the text clip set at ET
    (after the glyphs were painted) shows only inside the glyph outlines.
    """
    font, widths = minimal_truetype()
    first, last = min(widths), max(widths)
    w = b" ".join(b"%d" % widths[c] for c in range(first, last + 1))
    setup = b"0.2 0.4 0.8 rg 0.8 0.1 0.1 RG 4 w 1 j\n"
    content = (setup +
               b"BT /F1 48 Tf 40 230 Td 0 Tr (HI) Tj\n"
               b"0 -60 Td 1 Tr (HI) Tj\n"
               b"0 -60 Td 2 Tr (HI) Tj\n"
               b"0 -60 Td 3 Tr (HI) Tj 0 Tr (I) Tj ET")
    green, yellow = bytes([26, 179, 51]), bytes([242, 204, 26])
    checker = b"".join(green if (x + y) % 2 == 0 else yellow for y in range(6) for x in range(6))
    clip_pages = [8, 9, 10, 11]
    objects = [
        (1, catalog()),
        (2, pages([3] + clip_pages)),
        (3, page(mediabox=b"[0 0 300 300]", contents=4, font=5)),
        (4, stream(b"", content)),
        (5, b"<< /Type /Font /Subtype /TrueType /BaseFont /BroadsideMinimal /FirstChar %d /LastChar %d "
            b"/Widths [%s] /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R >>" % (first, last, w)),
        (6, b"<< /Type /FontDescriptor /FontName /BroadsideMinimal /Flags 32 /FontBBox [0 0 700 700] "
            b"/ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile2 7 0 R >>"),
        (7, stream(b"/Length1 %d" % len(font), font)),
    ]
    for index, mode in enumerate(range(4, 8)):
        objects.append((clip_pages[index], page(mediabox=b"[0 0 300 300]", contents=12 + index, resources=False,
                                                extra=b" /Resources << /Font << /F1 5 0 R >> /XObject << /Im1 16 0 R >> >>")))
    for index, mode in enumerate(range(4, 8)):
        objects.append((12 + index, stream(b"", setup + b"BT /F1 120 Tf 30 100 Td %d Tr (HI) Tj ET\n"
                                                    b"q 300 0 0 300 0 0 cm /Im1 Do Q" % mode)))
    objects.append((16, stream(b"/Type /XObject /Subtype /Image /Width 6 /Height 6 /ColorSpace /DeviceRGB /BitsPerComponent 8",
                               checker)))
    return simple_file(objects, binary=True)


def gen_text_rotated() -> bytes:
    """9.4.4 (the text rendering matrix) and 8.3.4: the embedded font of text-truetype-embedded.pdf at 24 pt, HI twice, rotated two
    ways. Line 1 is rotated 30 degrees by the text matrix (Tm [0.866025 0.5 -0.5 0.866025 100 500]); line 2 is rotated 90 degrees
    by the CTM (cm [0 1 -1 0 300 300]) with the text at the origin of the rotated space. Glyph boxes are rotated with the text."""
    font, widths = minimal_truetype()
    first, last = min(widths), max(widths)
    w = b" ".join(b"%d" % widths[c] for c in range(first, last + 1))
    content = (b"BT /F1 24 Tf 0.866025 0.5 -0.5 0.866025 100 500 Tm (HI) Tj ET\n"
               b"q 0 1 -1 0 300 300 cm BT /F1 24 Tf (HI) Tj ET Q")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, font=5)),
        (4, stream(b"", content)),
        (5, b"<< /Type /Font /Subtype /TrueType /BaseFont /BroadsideMinimal /FirstChar %d /LastChar %d "
            b"/Widths [%s] /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R >>" % (first, last, w)),
        (6, b"<< /Type /FontDescriptor /FontName /BroadsideMinimal /Flags 32 /FontBBox [0 0 700 700] "
            b"/ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile2 7 0 R >>"),
        (7, stream(b"/Length1 %d" % len(font), font)),
    ], binary=True)


def codes_content(lines: list[tuple[str, bytes]]) -> bytes:
    """One text line per (font resource, codes); codes as a hexadecimal string so any byte can be shown."""
    out = b"BT /%s 24 Tf 72 700 Td <%s> Tj" % (lines[0][0].encode(), lines[0][1].hex().upper().encode())
    for font, codes in lines[1:]:
        out += b" /%s 24 Tf 0 -36 Td <%s> Tj" % (font.encode(), codes.hex().upper().encode())
    return out + b" ET"


def font_file(fonts: list[bytes], codes: list[bytes], extra: list[tuple[int, bytes]] | None = None) -> bytes:
    """A page showing ``codes[i]`` in font ``F{i+1}`` (object 5 + i); ``extra`` objects follow the fonts."""
    refs = b" ".join(b"/F%d %d 0 R" % (i + 1, 5 + i) for i in range(len(fonts)))
    objects = [
        (1, catalog()),
        (2, pages()),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 4 0 R /Resources << /Font << %s >> >> >>" % (LETTER, refs)),
        (4, stream(b"", codes_content([("F%d" % (i + 1), c) for i, c in enumerate(codes)]))),
    ]
    objects += [(5 + i, body) for i, body in enumerate(fonts)]
    objects += extra or []
    return simple_file(objects)


def std14(base_font: bytes, entries: bytes = b"", subtype: bytes = b"Type1") -> bytes:
    """9.6.2.2: a non-embedded standard 14 font dictionary without FirstChar, LastChar, Widths or FontDescriptor."""
    return b"<< /Type /Font /Subtype /%s /BaseFont /%s%s >>" % (subtype, base_font, b" " + entries if entries else b"")


def gen_text_standard14_differences() -> bytes:
    """9.6.5.1 Table 112: an encoding dictionary without BaseEncoding on a non-embedded nonsymbolic font differs from
    StandardEncoding; codes 0x27 0x60 0x80 0x81 0xC8."""
    enc = b"/Encoding << /Type /Encoding /Differences [39 /quotesingle 128 /Euro /bullet 200 /Adieresis] >>"
    return font_file([std14(b"Helvetica", enc)], [b"\x27\x60\x80\x81\xc8"])


def gen_text_standard14_winansi_quirks() -> bytes:
    """Annex D.2 and its notes 1, 2, 3, 5, 6: the WinAnsiEncoding codes that differ from StandardEncoding or are
    shared by two names."""
    return font_file([HELVETICA], [b"\x27\x60\x7f\x81\x80\xa0\xad\x8e"])


def gen_text_standard14_macroman() -> bytes:
    """Annex D.2: MacRomanEncoding, its note 6 (0xCA space) and its differences from Mac OS Roman (9.6.5.4 Table 113:
    0xDB is currency, 0xAD is unused)."""
    return font_file([std14(b"Times-Roman", b"/Encoding /MacRomanEncoding")], [b"\x80\xca\xdb\xa5\xad"])


def gen_text_standard14_symbol() -> bytes:
    """9.6.5.1 and Annex D.5: the Symbol font's built-in encoding; F2 names WinAnsiEncoding, which a reader ignores for
    the non-embedded symbolic font (as pdf.js does, issue16464)."""
    return font_file([std14(b"Symbol"), std14(b"Symbol", b"/Encoding /WinAnsiEncoding")], [b"abg\xa0", b"abg\xa0"])


def gen_text_standard14_symbol_differences() -> bytes:
    """9.6.5.1 Table 112: without BaseEncoding the differences of a symbolic font apply to its built-in encoding,
    so 0x61 stays alpha."""
    enc = b"/Encoding << /Type /Encoding /Differences [66 /Gamma] >>"
    return font_file([std14(b"Symbol", enc)], [b"aB"])


def gen_text_standard14_zapfdingbats() -> bytes:
    """Annex D.6: the ZapfDingbats built-in encoding, including 0x80-0x8D, which its AFM file encodes but Table D.6
    does not list."""
    return font_file([std14(b"ZapfDingbats")], [b"\x21\x6c\x80\x8d"])


def gen_text_standard14_widths() -> bytes:
    """9.6.2.1 Table 109: a standard 14 font with all four of FirstChar, LastChar, Widths and FontDescriptor; the
    Widths override the font's metrics and other codes take MissingWidth (9.8.1 Table 120)."""
    font = std14(b"Courier", b"/FirstChar 65 /LastChar 66 /Widths [500 700] /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R")
    descriptor = (b"<< /Type /FontDescriptor /FontName /Courier /Flags 33 /FontBBox [-23 -250 715 805] /ItalicAngle 0 "
                  b"/Ascent 629 /Descent -157 /CapHeight 562 /XHeight 426 /StemV 51 /StemH 51 /MissingWidth 777 >>")
    return font_file([font], [b"ABC"], [(6, descriptor)])


def gen_text_standard14_alias() -> bytes:
    """9.6.2.2 and 9.6.3: a non-embedded TrueType font named /Arial,Bold, which readers take as Helvetica-Bold
    (PDFBox Standard14Fonts, pdf.js getStdFontMap)."""
    return font_file([std14(b"Arial,Bold", b"/Encoding /WinAnsiEncoding", subtype=b"TrueType")], [b"Hi!"])


def gen_text_nonembedded_substitute() -> bytes:
    """9.6.2.1 Table 109, 9.8.1 Table 120 and 9.8.2 Table 121: a non-embedded Type 1 font that is not a standard 14
    font, /BroadsideSerif-Italic, whose descriptor says serif, nonsymbolic and italic (Flags 98, ItalicAngle -12), so a
    reader without that font substitutes a similar one (Times-Italic) and keeps the Widths."""
    widths = b" ".join(b"611" if code == 83 else b"500" for code in range(83, 115))
    font = (b"<< /Type /Font /Subtype /Type1 /BaseFont /BroadsideSerif-Italic /FirstChar 83 /LastChar 114 /Widths ["
            + widths + b"] /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R >>")
    descriptor = (b"<< /Type /FontDescriptor /FontName /BroadsideSerif-Italic /Flags 98 /FontBBox [-169 -217 1010 883] "
                  b"/ItalicAngle -12 /Ascent 683 /Descent -217 /CapHeight 653 /XHeight 441 /StemV 76 >>")
    return font_file([font], [b"Serif"], [(6, descriptor)])


def gen_text_type1_symbolic_noencoding() -> bytes:
    """9.6.5.1 and 9.8.2: a non-embedded symbolic Type 1 font that is not a standard 14 font and has no Encoding; its
    built-in encoding is unknown without its program, and its widths come from Widths."""
    font = (b"<< /Type /Font /Subtype /Type1 /BaseFont /BroadsideSymbolic /FirstChar 65 /LastChar 67 "
            b"/Widths [600 650 700] /FontDescriptor 6 0 R >>")
    descriptor = (b"<< /Type /FontDescriptor /FontName /BroadsideSymbolic /Flags 4 /FontBBox [0 -200 1000 800] "
                  b"/ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 >>")
    return font_file([font], [b"ABC"], [(6, descriptor)])


def truetype_file(font: bytes, base_font: bytes, flags: int, first: int, widths: list[int], encoding: bytes | None,
                  codes: bytes) -> bytes:
    """A page showing ``codes`` in an embedded TrueType font (9.6.3, 9.8, 9.9 Table 125: Length1 is the program length)."""
    enc = b" /Encoding " + encoding if encoding is not None else b""
    w = b" ".join(b"%d" % x for x in widths)
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>" % LETTER),
        (4, stream(b"", codes_content([("F1", codes)]))),
        (5, b"<< /Type /Font /Subtype /TrueType /BaseFont /%s /FirstChar %d /LastChar %d /Widths [%s]%s "
            b"/FontDescriptor 6 0 R >>" % (base_font, first, first + len(widths) - 1, w, enc)),
        (6, b"<< /Type /FontDescriptor /FontName /%s /Flags %d /FontBBox [-300 0 700 1400] /ItalicAngle 0 /Ascent 800 "
            b"/Descent -200 /CapHeight 700 /StemV 200 /FontFile2 7 0 R >>" % (base_font, flags)),
        (7, stream(b"/Length1 %d" % len(font), font)),
    ], binary=True)


def gen_text_truetype_composite() -> bytes:
    """9.6.3, 9.6.5.4, 9.9: simple glyphs with off-curve points (an all-off-curve contour, a contour starting off-curve),
    short, same and repeated coordinate flags, and composite glyphs with every argument and transform form of the
    OpenType 'glyf' table (word and byte offsets, scale with SCALED/UNSCALED/neither offset flag, x-and-y scale, 2x2,
    point matching, nesting, USE_MY_METRICS, instructions). hmtx has fewer advances than glyphs; the (3,1) format 4
    cmap has a glyphIdArray segment (with a 0 entry that stays 0) and negative deltas. Glyph 15 has lsb != xMin."""
    I = ttf_rect(100, 0, 300, 700)
    glyphs = [
        TtfGlyph(),                                                                          # 0 .notdef
        I,                                                                                   # 1 'I'
        TtfGlyph([[(250, 0, False), (500, 250, False), (250, 500, False), (0, 250, False)]]),  # 2 'o': all off-curve
        TtfGlyph([[(0, 0, False), (200, 0, True), (200, 200, True), (0, 200, True)]]),        # 3 'c': starts off-curve
        TtfGlyph(components=[(ARG_WORDS | ARGS_XY, 1, 400, 300, b"")]),                      # 4 word offset
        TtfGlyph(components=[(ARGS_XY, 1, 10, 20, b"")]),                                    # 5 byte offset
        TtfGlyph(components=[(ARGS_XY | HAVE_SCALE | SCALED_OFFSET, 1, 100, 40, f2dot14(0.5))]),    # 6
        TtfGlyph(components=[(ARGS_XY | HAVE_SCALE | UNSCALED_OFFSET, 1, 100, 40, f2dot14(0.5))]),  # 7
        TtfGlyph(components=[(ARGS_XY | HAVE_SCALE, 1, 100, 40, f2dot14(0.5))]),                    # 8
        TtfGlyph(components=[(ARG_WORDS | ARGS_XY | HAVE_X_AND_Y_SCALE, 1, 400, 0,
                              f2dot14(-1) + f2dot14(1))]),                                   # 9 mirror
        TtfGlyph(components=[(ARG_WORDS | ARGS_XY | HAVE_TWO_BY_TWO, 1, 700, 0,
                              f2dot14(0) + f2dot14(1) + f2dot14(-1) + f2dot14(0))]),         # 10 rotation by 90
        TtfGlyph(components=[(ARGS_XY, 1, 0, 0, b""), (0, 1, 2, 0, b"")]),                   # 11 point matching
        TtfGlyph(components=[(ARGS_XY, 5, 0, 100, b"")]),                                    # 12 nested
        TtfGlyph(components=[(ARGS_XY | USE_MY_METRICS, 3, 50, 0, b"")]),                    # 13 USE_MY_METRICS
        TtfGlyph(components=[(ARGS_XY, 2, 0, 0, b"")], instructions=b"\x00\x01\x02"),        # 14 instructions
        ttf_rect(100, 0, 300, 700),                                                          # 15 lsb 150, xMin 100
    ]
    advances = [500, 400, 500, 300, 700, 400, 400, 400, 400, 400, 700, 600]
    metrics = []
    for gid in range(len(glyphs)):
        lsb = _glyph_bbox(glyphs, gid)[0] + (50 if gid == 15 else 0)
        metrics.append((advances[min(gid, len(advances) - 1)], lsb))
    cmap = cmap_table([(3, 1, cmap_format4([
        (0x30, 0x3C, 1, [g - 1 for g in range(4, 15)] + [0, 14]),  # '0'..':' -> 4..14, ';' -> 0, '<' -> 15
        (0x49, 0x49, 1 - 0x49, None),
        (0x63, 0x63, 3 - 0x63, None),
        (0x6F, 0x6F, 2 - 0x6F, None),
    ]))])
    font = ttf_font(glyphs, metrics, len(advances), cmap, post_table(0x00030000), "BroadsideComposite")
    codes = b"Ioc0123456789:;<"
    gids = {0x49: 1, 0x6F: 2, 0x63: 3, 0x3B: 0, 0x3C: 15}
    gids.update({0x30 + i: 4 + i for i in range(11)})
    widths = [metrics[gids[c]][0] if c in gids else 0 for c in range(0x30, 0x70)]
    return truetype_file(font, b"BroadsideComposite", 32, 0x30, widths, b"/WinAnsiEncoding", codes)


def gen_text_truetype_symbolic() -> bytes:
    """9.6.5.4: a symbolic font (Flags 4) without Encoding selects glyphs by code: the (3,0) subtable at 0xF000 + code
    comes before the (1,0) subtable, which maps the same codes to other glyphs; code 0x44 is only in (1,0)."""
    glyphs = [TtfGlyph(), ttf_rect(100, 0, 300, 700), ttf_rect(100, 0, 500, 500), ttf_rect(100, 0, 700, 300)]
    metrics = [(500, 0), (400, 100), (600, 100), (800, 100)]
    cmap = cmap_table([
        (1, 0, cmap_format0({0x41: 3, 0x42: 2, 0x43: 1, 0x44: 2})),
        (3, 0, cmap_format4([(0xF041, 0xF043, 1 - 0xF041, None)])),
    ])
    font = ttf_font(glyphs, metrics, len(metrics), cmap, post_table(0x00030000), "BroadsideSymbolic")
    return truetype_file(font, b"BroadsideSymbolic", 4, 0x41, [400, 600, 800, 600], None, b"ABCD")


def gen_text_truetype_macroman() -> bytes:
    """9.6.5.4 and Table 113: a nonsymbolic font whose program has only a (1,0) cmap (format 6): names from the encoding
    (WinAnsi base with Differences) map to Mac OS Roman codes (Euro is 219, eacute 0x8E); a name with no Mac OS Roman code
    (brds.alt) is found through the 'post' format 2 names."""
    glyphs = [TtfGlyph(), ttf_rect(100, 0, 300, 700), ttf_rect(100, 0, 500, 500), ttf_rect(100, 0, 700, 300)]
    metrics = [(500, 0), (400, 100), (600, 100), (800, 100)]
    ids = [0] * (0xDB - 0x8E + 1)
    ids[0] = 2            # 0x8E eacute
    ids[0xDB - 0x8E] = 1  # 0xDB Euro (Table 113)
    cmap = cmap_table([(1, 0, cmap_format6(0x8E, ids))])
    post = post_table(0x00020000, [".notdef", "Euro", "eacute", "brds.alt"])
    font = ttf_font(glyphs, metrics, len(metrics), cmap, post, "BroadsideMacRoman")
    widths = [0] * (0xE9 - 0x80 + 1)
    widths[0], widths[1], widths[0xE9 - 0x80] = 400, 800, 600
    return truetype_file(font, b"BroadsideMacRoman", 32, 0x80, widths,
                         b"<< /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [129 /brds.alt] >>",
                         b"\x80\xe9\x81")


def gen_text_truetype_loca_long() -> bytes:
    """9.6.5.4 and the OpenType 'loca' table: long offsets (indexToLocFormat 1) with an odd-length, unpadded glyph; the
    only cmap is (3,10) format 12, a Unicode subtable that stands in for (3,1); 'post' version 1.0."""
    H = TtfGlyph([[(x, y, True) for x, y in [(100, 0), (100, 700), (300, 700), (300, 400), (500, 400), (500, 700),
                                             (700, 700), (700, 0), (500, 0), (500, 300), (300, 300), (300, 0)]]],
                 instructions=b"\x00")
    glyphs = [TtfGlyph(), H, ttf_rect(100, 0, 300, 700)]
    metrics = [(500, 0), (800, 100), (400, 100)]
    cmap = cmap_table([(3, 10, cmap_format12([(0x48, 0x49, 1), (0x1F600, 0x1F600, 2)]))])
    font = ttf_font(glyphs, metrics, len(metrics), cmap, post_table(0x00010000), "BroadsideLongLoca",
                    long_loca=True, pad=False)
    assert len(_encode_glyph(glyphs, 1)) % 2 == 1
    return truetype_file(font, b"BroadsideLongLoca", 32, 0x48, [800, 400], b"/WinAnsiEncoding", b"HI")


def cff_file(subtype: bytes, font: bytes, flags: int, widths: dict[int, int], encoding: bytes | None,
             codes: bytes) -> bytes:
    """A page showing ``codes`` in a Type 1 font dictionary whose program is a FontFile3 stream (9.6.2, 9.9 Tables
    124 and 125: Subtype required, no Length1/2/3)."""
    first, last = min(widths), max(widths)
    w = b" ".join(b"%d" % widths.get(c, 0) for c in range(first, last + 1))
    enc = b" /Encoding " + encoding if encoding is not None else b""
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>" % LETTER),
        (4, stream(b"", codes_content([("F1", codes)]))),
        (5, b"<< /Type /Font /Subtype /Type1 /BaseFont /BroadsideCff /FirstChar %d /LastChar %d /Widths [%s]%s "
            b"/FontDescriptor 6 0 R >>" % (first, last, w, enc)),
        (6, b"<< /Type /FontDescriptor /FontName /BroadsideCff /Flags %d /FontBBox [0 0 700 850] /ItalicAngle 0 "
            b"/Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile3 7 0 R >>" % flags),
        (7, stream(b"/Subtype /" + subtype, font)),
    ], binary=True)


def gen_text_cff_embedded() -> bytes:
    """9.6.5.2, 9.9 (Tables 124, 125): an embedded CFF program (FontFile3 /Type1C) in a symbolic Type 1 font with no
    Encoding, so the program's custom encoding (TN 5176 section 12, with a supplement) selects the glyphs. Shows H I O
    (lines with hints, subroutines, curves), Aacute (endchar seac), the supplement code 0x61 (A) and S (flex, div);
    outlines in minimal_cff()."""
    font, glyphs = minimal_cff()
    widths = {code: advance for _, code, advance in glyphs}
    widths[0x61] = 600
    return cff_file(b"Type1C", font, 4, widths, None, b"HIO\xc1aS")


def gen_text_opentype_cff_embedded() -> bytes:
    """9.6.5.2, 9.9 (Table 124 OpenType, p.370): the same CFF program inside an OpenType font (FontFile3 /OpenType)
    in a nonsymbolic Type 1 font with WinAnsiEncoding: the codes' glyph names are looked up in the CFF charset, not
    the "cmap" table. Shows H I O, Aacute (0xC1), A, S and acute (0xB4)."""
    _, glyphs = minimal_cff()
    winansi = {"H": 0x48, "I": 0x49, "O": 0x4F, "A": 0x41, "acute": 0xB4, "Aacute": 0xC1, "S": 0x53}
    widths = {winansi[name]: advance for name, _, advance in glyphs}
    return cff_file(b"OpenType", minimal_otf_cff(), 32, widths, b"/WinAnsiEncoding", b"HIO\xc1AS\xb4")
# ---------------------------------------------------------------------------
# Type 1 font programs (9.9 Table 125; Adobe Type 1 Font Format, TN 5015, TN 5040)
# ---------------------------------------------------------------------------

T1_OPS = {"hstem": 1, "vstem": 3, "vmoveto": 4, "rlineto": 5, "hlineto": 6, "vlineto": 7, "rrcurveto": 8,
          "closepath": 9, "callsubr": 10, "return": 11, "hsbw": 13, "endchar": 14, "rmoveto": 21, "hmoveto": 22,
          "vhcurveto": 30, "hvcurveto": 31}
T1_ESCAPES = {"dotsection": 0, "vstem3": 1, "hstem3": 2, "seac": 6, "sbw": 7, "div": 12, "callothersubr": 16,
              "pop": 17, "setcurrentpoint": 33}


def t1_num(v: int) -> bytes:
    """Type 1 Font Format 6.2: charstring number encoding."""
    if -107 <= v <= 107:
        return bytes([v + 139])
    if 108 <= v <= 1131:
        v -= 108
        return bytes([(v >> 8) + 247, v & 0xFF])
    if -1131 <= v <= -108:
        v = -v - 108
        return bytes([(v >> 8) + 251, v & 0xFF])
    return b"\xff" + struct.pack(">i", v)


def t1_charstring(program: str) -> bytes:
    """A plaintext charstring from text: integers and command names (6.4, Appendix 2)."""
    out = b""
    for token in program.split():
        if token in T1_OPS:
            out += bytes([T1_OPS[token]])
        elif token in T1_ESCAPES:
            out += bytes([12, T1_ESCAPES[token]])
        else:
            out += t1_num(int(token))
    return out


def t1_encrypt(plain: bytes, r: int) -> bytes:
    """Type 1 Font Format 7.1: c = p ^ (r >> 8); r = ((c + r) * 52845 + 22719) mod 65536."""
    out = bytearray()
    for p in plain:
        c = p ^ (r >> 8)
        r = ((c + r) * 52845 + 22719) & 0xFFFF
        out.append(c)
    return bytes(out)


def t1_decrypt(cipher: bytes, r: int) -> bytes:
    out = bytearray()
    for c in cipher:
        out.append(c ^ (r >> 8))
        r = ((c + r) * 52845 + 22719) & 0xFFFF
    return bytes(out)


def t1_eexec(plain: bytes, label: str) -> bytes:
    """7.2: eexec encryption with four leading bytes chosen so that the first cipher byte is not white space and not all
    of the first four are hexadecimal digits (the binary form a reader can tell from the hexadecimal one)."""
    hexdigits = set(b"0123456789abcdefABCDEF")
    i = 0
    while True:
        cipher = t1_encrypt(fixed_bytes("%s:%d" % (label, i), 4) + plain, 55665)
        if cipher[0] not in b" \t\r\n" and not all(b in hexdigits for b in cipher[:4]):
            return cipher
        i += 1


# The glyphs of BroadsideT1 (glyph space 1000 units per em). Each exercises a part of the charstring language:
# hints, h/v line and curve shortcuts, nested subroutines, flex (Subrs 0-2, 8.3-8.4), hint replacement (OtherSubrs 3,
# 8.2), the 5-byte number form with div, closepath leaving the current point, sbw, and seac (6.4, TN 5015 errata).
T1_SUBRS = [
    "3 0 callothersubr pop pop setcurrentpoint return",   # 0: flex end (8.4)
    "0 1 callothersubr return",                            # 1: flex start
    "0 2 callothersubr return",                            # 2: flex point
    "return",                                              # 3: hint replacement fallback
    "0 0 rmoveto 6 callsubr closepath return",             # 4: the I stem, through subr 6
    "0 100 hstem 600 100 hstem 0 100 vstem return",        # 5: replacement hints for E
    "200 hlineto 700 vlineto -200 hlineto return",         # 6: nested in 4
]
T1_GLYPHS = [
    (".notdef", "0 500 hsbw endchar"),
    ("H", "100 800 hsbw 0 200 vstem 400 200 vstem 0 0 rmoveto 200 hlineto 300 vlineto 200 hlineto -300 vlineto "
          "200 hlineto 700 vlineto -200 hlineto -300 vlineto -200 hlineto 300 vlineto -200 hlineto closepath endchar"),
    ("I", "100 400 hsbw 4 callsubr endchar"),
    ("O", "50 800 hsbw 0 350 rmoveto -193 157 -157 193 vhcurveto 193 157 157 193 hvcurveto "
          "0 193 -157 157 -193 0 rrcurveto -193 -157 -157 -193 hvcurveto closepath endchar"),
    ("F", "100 300 hsbw 0 -10 rmoveto 1 callsubr 50 0 rmoveto 2 callsubr -35 0 rmoveto 2 callsubr "
          "10 10 rmoveto 2 callsubr 25 0 rmoveto 2 callsubr 25 0 rmoveto 2 callsubr 10 -10 rmoveto 2 callsubr "
          "15 0 rmoveto 2 callsubr 50 200 -10 0 callsubr 100 vlineto -100 hlineto closepath endchar"),
    ("E", "100 600 hsbw 0 100 hstem 0 0 rmoveto 5 1 3 callothersubr pop callsubr 400 hlineto 100 vlineto "
          "-300 hlineto 500 vlineto 300 hlineto 100 vlineto -400 hlineto closepath dotsection endchar"),
    ("T", "50 500000 1000 div hsbw 0 600 rmoveto 400 hlineto 100 vlineto -400 hlineto closepath "
          "150 -700 rmoveto 100 hlineto 600 vlineto -100 hlineto closepath endchar"),
    ("A", "20 740 hsbw 0 0 rmoveto 200 hlineto 150 500 rlineto 150 -500 rlineto 200 hlineto -250 700 rlineto "
          "-200 hlineto closepath endchar"),
    ("acute", "200 0 400 0 sbw 0 600 rmoveto 100 hlineto 100 100 rlineto -100 hlineto closepath endchar"),
    ("Aacute", "20 740 hsbw 200 150 150 65 194 seac"),
]
# Codes of the built-in encoding; 49 ('1') and 193 map glyphs StandardEncoding would not.
T1_ENCODING = [(49, "H"), (65, "A"), (69, "E"), (70, "F"), (72, "H"), (73, "I"), (79, "O"), (84, "T"),
               (193, "Aacute"), (194, "acute")]
T1_TEXT = b"1HIOFETA\xc1"


def minimal_type1() -> tuple[bytes, bytes, bytes]:
    """A synthesized Type 1 program (no licence): clear text, eexec-encrypted portion, fixed portion (T1 2.2-2.6).
    Entries alternate between the RD/ND/NP and -|/|-/| procedure names (2.5)."""
    encoding = b"".join(b"dup %d /%s put\n" % (code, name.encode()) for code, name in T1_ENCODING)
    clear = (b"%!PS-AdobeFont-1.0: BroadsideT1 001.000\n"
             b"%%Title: BroadsideT1\n"
             b"11 dict begin\n"
             b"/FontInfo 2 dict dup begin\n"
             b"/FullName (Broadside Type 1 \\(synthesized\\)) readonly def\n"
             b"/Notice (Synthesized for the Broadside corpus) readonly def\n"
             b"end readonly def\n"
             b"/FontName /BroadsideT1 def\n"
             b"/PaintType 0 def\n"
             b"/FontType 1 def\n"
             b"/FontMatrix [0.001 0 0 0.001 0 0] readonly def\n"
             b"/FontBBox {0 -10 750 850} readonly def\n"
             b"/Encoding 256 array\n"
             b"0 1 255 {1 index exch /.notdef put} for\n" + encoding +
             b"readonly def\n"
             b"currentfile eexec\n")

    def entry(cs: str) -> bytes:
        return t1_encrypt(b"\x00\x00\x00\x00" + t1_charstring(cs), 4330)

    private = (b"dup /Private 10 dict dup begin\n"
               b"/RD{string currentfile exch readstring pop}executeonly def\n"
               b"/ND{noaccess def}executeonly def\n"
               b"/NP{noaccess put}executeonly def\n"
               b"/-|{string currentfile exch readstring pop}executeonly def\n"
               b"/|-{noaccess def}executeonly def\n"
               b"/|{noaccess put}executeonly def\n"
               b"/BlueValues [-10 0 700 710] def\n"
               b"/MinFeature{16 16}def\n"
               b"/password 5839 def\n"
               b"/lenIV 4 def\n"
               b"/OtherSubrs [{} {} {} {systemdict /internaldict known not {pop 3} {1183615869 systemdict "
               b"/internaldict get exec dup /startlock known {/startlock get exec} {dup /strtlck known "
               b"{/strtlck get exec} {pop 3} ifelse} ifelse} ifelse} executeonly] noaccess def\n"
               b"/Subrs %d array\n" % len(T1_SUBRS))
    for i, cs in enumerate(T1_SUBRS):
        data = entry(cs)
        rd, np = (b"RD", b"NP") if i % 2 == 0 else (b"-|", b"|")
        private += b"dup %d %d %s %s %s\n" % (i, len(data), rd, data, np)
    private += b"ND\n2 index /CharStrings %d dict dup begin\n" % len(T1_GLYPHS)
    for i, (name, cs) in enumerate(T1_GLYPHS):
        data = entry(cs)
        rd, nd = (b"RD", b"ND") if i % 2 == 0 else (b"-|", b"|-")
        private += b"/%s %d %s %s %s\n" % (name.encode(), len(data), rd, data, nd)
    private += b"end\nend\nreadonly put\nnoaccess put\ndup/FontName get exch definefont pop\nmark currentfile closefile\n"
    fixed = (b"0" * 64 + b"\n") * 8 + b"cleartomark\n"
    return clear, t1_eexec(private, "type1-eexec"), fixed


def type1_file(program: bytes, lengths: tuple[int, int, int]) -> bytes:
    """A page showing every glyph of BroadsideT1, embedded with FontFile and no /Encoding, so the program's built-in
    encoding applies (9.6.2.1 Table 109, 9.6.5.2, 9.9 Table 125)."""
    first, last = min(T1_TEXT), max(T1_TEXT)
    width_of = {"H": 800, "I": 400, "O": 800, "F": 300, "E": 600, "T": 500, "A": 740, "Aacute": 740, "acute": 400}
    names = dict(T1_ENCODING)
    w = b" ".join(b"%d" % width_of.get(names.get(c, ""), 0) for c in range(first, last + 1))
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>" % LETTER),
        (4, stream(b"", codes_content([("F1", T1_TEXT)]))),
        (5, b"<< /Type /Font /Subtype /Type1 /BaseFont /BroadsideT1 /FirstChar %d /LastChar %d /Widths [%s] "
            b"/FontDescriptor 6 0 R >>" % (first, last, w)),
        (6, b"<< /Type /FontDescriptor /FontName /BroadsideT1 /Flags 32 /FontBBox [0 -10 750 850] /ItalicAngle 0 "
            b"/Ascent 850 /Descent -10 /CapHeight 700 /StemV 100 /FontFile 7 0 R >>"),
        (7, stream(b"/Length1 %d /Length2 %d /Length3 %d" % lengths, program)),
    ], binary=True)


def gen_text_type1_embedded() -> bytes:
    """9.9 Table 125: an embedded Type 1 program in the PDF layout (clear text, binary eexec portion, 512 zeros and
    cleartomark), its lengths exact; the font dictionary has no Encoding (9.6.5.2: the program's applies)."""
    clear, cipher, fixed = minimal_type1()
    return type1_file(clear + cipher + fixed, (len(clear), len(cipher), len(fixed)))


def pfb_segment(kind: int, data: bytes = b"") -> bytes:
    """TN 5040 3.3 Table 1: 128, type (1 ASCII, 2 binary, 3 end of file), 4-byte little-endian length, data."""
    return bytes([128, kind]) + (struct.pack("<I", len(data)) + data if kind != 3 else b"")


def gen_text_type1_pfb() -> bytes:
    """A whole PFB file (TN 5040) as the FontFile, the binary portion split over two segments; ISO 32000-2 9.9 wants the
    unwrapped program, so a reader strips the segment headers with a diagnostic. Lengths are the unwrapped portions."""
    clear, cipher, fixed = minimal_type1()
    half = len(cipher) // 2
    pfb = (pfb_segment(1, clear) + pfb_segment(2, cipher[:half]) + pfb_segment(2, cipher[half:]) +
           pfb_segment(1, fixed) + pfb_segment(3))
    return type1_file(pfb, (len(clear), len(cipher), len(fixed)))


def gen_text_type1_hex_eexec() -> bytes:
    """A PFA-style program: the eexec portion in hexadecimal, 64 digits per line (Type 1 Font Format 7.2); ISO 32000-2
    9.9 allows only the binary form. Length2 counts the hexadecimal text."""
    clear, cipher, fixed = minimal_type1()
    digits = cipher.hex().encode()
    hex_text = b"".join(digits[i:i + 64] + b"\n" for i in range(0, len(digits), 64))
    return type1_file(clear + hex_text + fixed, (len(clear), len(hex_text), len(fixed)))


def gen_text_type1_bad_lengths() -> bytes:
    """Length1 five bytes short of the clear text (pdf.js issue5686), Length2 larger than the stream (issue3928 has
    such values), Length3 0 and no fixed portion."""
    clear, cipher, _ = minimal_type1()
    return type1_file(clear + cipher, (len(clear) - 5, 99999999999, 0))
# Composite fonts (clause 9.7): Type 0 font over a CIDFontType2 descendant
# ---------------------------------------------------------------------------

def cmap_stream(name: bytes, body: bytes, cmap_type: int = 1, extra: bytes = b"", wmode: int | None = None,
                registry: bytes = b"Adobe", ordering: bytes = b"Identity", supplement: int = 0) -> bytes:
    """A CMap file (Adobe TN 5014 §7, TN 5099 §1.3) as a stream (9.7.5.3 Table 118); ``body`` holds the range blocks."""
    ros = b"<< /Registry (%s) /Ordering (%s) /Supplement %d >>" % (registry, ordering, supplement)
    text = (b"%!PS-Adobe-3.0 Resource-CMap\n/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n"
            b"/CIDSystemInfo 3 dict dup begin\n  /Registry (" + registry + b") def\n  /Ordering (" + ordering
            + b") def\n  /Supplement %d def\nend def\n/CMapName /%s def\n/CMapType %d def\n" % (supplement, name, cmap_type))
    if wmode is not None:
        text += b"/WMode %d def\n" % wmode
    text += body + b"endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n"
    entries = b"/Type /CMap /CMapName /%s /CIDSystemInfo %s" % (name, ros)
    if wmode is not None:
        entries += b" /WMode %d" % wmode
    return stream(entries + extra, text)


def to_unicode(codespace: bytes, mappings: bytes) -> bytes:
    """9.10.3 ToUnicode CMap: a codespace block and bfchar/bfrange blocks (TN 5099 §1.4)."""
    return cmap_stream(b"Adobe-Identity-UCS", codespace + mappings, cmap_type=2, ordering=b"UCS")


def cid_file(encoding: bytes, cid_entries: bytes, codes: list[bytes], tounicode: bytes,
             extra: list[tuple[int, bytes]] | None = None, origin: bytes = b"72 700") -> bytes:
    """A page showing each of ``codes`` (one Tj each) in a Type 0 font (9.7.6.1 Table 119) whose descendant is an
    embedded CIDFontType2 (9.7.4.1 Table 115) over ``minimal_truetype()``: GID 1 'H' 800, GID 2 'I' 400, upem 1000."""
    font, _ = minimal_truetype()
    shows = b" ".join((b"<%s> Tj" % c.hex().upper().encode()) if c[:1] != b"(" else c + b" Tj" for c in codes)
    content = b"BT /F1 24 Tf " + origin + b" Td " + shows + b" ET"
    objects = [
        (1, catalog()),
        (2, pages()),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>" % LETTER),
        (4, stream(b"", content)),
        (5, b"<< /Type /Font /Subtype /Type0 /BaseFont /BroadsideMinimal /Encoding %s /DescendantFonts [8 0 R] "
            b"/ToUnicode 9 0 R >>" % encoding),
        (6, b"<< /Type /FontDescriptor /FontName /BroadsideMinimal /Flags 4 /FontBBox [0 0 700 700] /ItalicAngle 0 "
            b"/Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile2 7 0 R >>"),
        (7, stream(b"/Length1 %d" % len(font), font)),
        (8, b"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /BroadsideMinimal "
            b"/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor 6 0 R %s >>"
            % cid_entries),
        (9, tounicode),
    ]
    return simple_file(objects + (extra or []), binary=True)


def gen_text_cid_identity_h() -> bytes:
    """9.7.4.1 Table 115, 9.7.4.3, 9.7.5.2, 9.7.6: Identity-H over CIDFontType2 with CIDToGIDMap /Identity; W in both
    forms (1 [800] and 2 2 400) and DW 600. Codes 0001 0003 0002: CID 3 is past the program's 3 glyphs, so it shows
    the CID 0 glyph with the DW width."""
    tu = to_unicode(b"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n",
                    b"2 beginbfchar\n<0001> <0048>\n<0003> <0020>\nendbfchar\n"
                    b"1 beginbfrange\n<0002> <0002> <0049>\nendbfrange\n")
    return cid_file(b"/Identity-H", b"/CIDToGIDMap /Identity /DW 600 /W [1 [800] 2 2 400]",
                    [b"\x00\x01\x00\x03\x00\x02"], tu)


def gen_text_lines_rotated() -> bytes:
    """9.4.2 Table 106 (Tm, TL, T*) and 9.4.4: Helvetica 12 pt, leading 14, two lines at each of three text matrices: upright
    [1 0 0 1 72 700], rotated 90 degrees [0 1 -1 0 400 500] and rotated 30 degrees [0.866025 0.5 -0.5 0.866025 72 300].
    Each pair is "<angle> degrees" then T* "second line", so every line holds two words and runs along its own baseline."""
    lines = b""
    for matrix, angle in ((b"1 0 0 1 72 700", b"Zero"), (b"0 1 -1 0 400 500", b"Ninety"),
                          (b"0.866025 0.5 -0.5 0.866025 72 300", b"Thirty")):
        lines += b" %s Tm (%s degrees) Tj T* (second line) Tj" % (matrix, angle)
    return text_file(stream(b"", b"BT /F1 12 Tf 14 TL" + lines + b" ET"))


def gen_text_tagged_replacements() -> bytes:
    """14.8.2.5 logical content order, 14.7.5 content items, 14.8.2.2 artifacts and 14.9 element-level Lang, Alt, ActualText
    and E. A PDF 2.0 tagged page whose content paints its sequences out of logical order: Document > [H1 (MCID 0),
    P /Lang (de-DE) > Span /ActualText (Drucker) over MCIDs 1 and 2 ("Druk-" and "ker" on two lines, 14.9.4 EXAMPLE),
    P > [Span /E (Doctor) (MCID 3, "Dr."), MCID 4 "Healwell"] (14.9.5 EXAMPLE), Figure /Alt (A star) (MCID 5, "*"),
    Artifact (2.0 namespace) holding a line number (MCID 6, "12"), P whose content item is form Fm1 (OBJR, StructParent 1,
    "In a form"), P whose content item is MCID 0 of form Fm2 (MCR with Stm; Fm2 has StructParents 2, "Form text"),
    P (MCID 7, "Last")]. One line ("Stray") is in no marked-content sequence, so not in the tree: an artifact (14.8.2.2.2)."""
    content = b"\n".join([
        b"/P <</MCID 7>> BDC BT /F1 12 Tf 72 500 Td (Last) Tj ET EMC",
        b"/Fm2 Do",
        b"BT /F1 12 Tf 72 100 Td (Stray) Tj ET",
        b"/Figure <</MCID 5>> BDC BT /F1 12 Tf 72 580 Td (*) Tj ET EMC",
        b"/Span <</MCID 3>> BDC BT /F1 12 Tf 72 600 Td (Dr.) Tj ET EMC",
        b"/P <</MCID 4>> BDC BT /F1 12 Tf 92 600 Td (Healwell) Tj ET EMC",
        b"/H1 <</MCID 0>> BDC BT /F1 24 Tf 72 700 Td (Title) Tj ET EMC",
        b"/Span <</MCID 1>> BDC BT /F1 12 Tf 72 660 Td (Druk-) Tj ET EMC",
        b"/Span <</MCID 2>> BDC BT /F1 12 Tf 72 645 Td (ker) Tj ET EMC",
        b"/LineNum <</MCID 6>> BDC BT /F1 8 Tf 40 660 Td (12) Tj ET EMC",
        b"/Fm1 Do",
    ])
    fonts = b"/Resources << /Font << /F1 6 0 R >> >>"
    ns = b"/NS 9 0 R"
    id0 = file_id("text-tagged-replacements").hex().encode()

    def elem(s: bytes, parent: int, extra: bytes) -> bytes:
        return b"<< /Type /StructElem /S /%s /P %d 0 R %s %s >>" % (s, parent, ns, extra)

    return simple_file([
        (1, catalog(b" /MarkInfo << /Marked true >> /StructTreeRoot 10 0 R /Lang (en-US)")),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << /Font << /F1 6 0 R >> /XObject << /Fm1 7 0 R /Fm2 8 0 R >> >> /StructParents 0")),
        (4, stream(b"", content)),
        (6, HELVETICA),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 612 792] /StructParent 1 " + fonts,
                   b"BT /F1 12 Tf 72 540 Td (In a form) Tj ET")),
        (8, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 612 792] /StructParents 2 " + fonts,
                   b"/P <</MCID 0>> BDC BT /F1 12 Tf 72 520 Td (Form text) Tj ET EMC")),
        (9, b"<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>"),
        (10, b"<< /Type /StructTreeRoot /K [11 0 R] /Namespaces [9 0 R] "
             b"/ParentTree << /Nums [0 [12 0 R 14 0 R 14 0 R 16 0 R 15 0 R 17 0 R 18 0 R 20 0 R] 1 19 0 R 2 [21 0 R]] >> "
             b"/ParentTreeNextKey 3 >>"),
        (11, elem(b"Document", 10, b"/K [12 0 R 13 0 R 15 0 R 17 0 R 18 0 R 19 0 R 21 0 R 20 0 R]")),
        (12, elem(b"H1", 11, b"/Pg 3 0 R /K 0")),
        (13, elem(b"P", 11, b"/Lang (de-DE) /K [14 0 R]")),
        (14, elem(b"Span", 13, b"/Pg 3 0 R /ActualText (Drucker) /K [1 2]")),
        (15, elem(b"P", 11, b"/Pg 3 0 R /K [16 0 R 4]")),
        (16, elem(b"Span", 15, b"/Pg 3 0 R /E (Doctor) /K 3")),
        (17, elem(b"Figure", 11, b"/Pg 3 0 R /Alt (A star) /K 5")),
        (18, elem(b"Artifact", 11, b"/Pg 3 0 R /K 6")),
        (19, elem(b"P", 11, b"/Pg 3 0 R /K << /Type /OBJR /Obj 7 0 R >>")),
        (20, elem(b"P", 11, b"/Pg 3 0 R /K 7")),
        (21, elem(b"P", 11, b"/K << /Type /MCR /Pg 3 0 R /Stm 8 0 R /MCID 0 >>")),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_text_tagged_spanning() -> bytes:
    """14.7.5.2 marked-content items on two pages, 14.8.2.5 logical content order and 14.9.3/14.9.4 element-level Alt and
    ActualText over content that spans a page break. A PDF 2.0 tagged file of two pages: Document > [P (page 1 MCID 0,
    "Before"), Span /ActualText (Drucker) over MCRs page 1 MCID 1 ("Druk-", the last line of page 1) and page 2 MCID 0 ("ker",
    the first line of page 2), Figure /Alt (Two stars) over MCRs page 1 MCID 2 and page 2 MCID 1 ("*" on each page),
    P (page 2 MCID 2, "After")]. Each element's content starts on page 1, so its replacement belongs there once."""
    def line(tag: bytes, mcid: int, y: int, text: bytes) -> bytes:
        return b"/%s <</MCID %d>> BDC BT /F1 12 Tf 72 %d Td (%s) Tj ET EMC" % (tag, mcid, y, text)

    first = b"\n".join([line(b"P", 0, 700, b"Before"), line(b"Span", 1, 680, b"Druk-"), line(b"Figure", 2, 660, b"*")])
    second = b"\n".join([line(b"Span", 0, 700, b"ker"), line(b"Figure", 1, 680, b"*"), line(b"P", 2, 660, b"After")])
    resources = b" /Resources << /Font << /F1 7 0 R >> >>"
    ns = b"/NS 9 0 R"
    id0 = file_id("text-tagged-spanning").hex().encode()

    def elem(s: bytes, extra: bytes, parent: int = 11) -> bytes:
        return b"<< /Type /StructElem /S /%s /P %d 0 R %s %s >>" % (s, parent, ns, extra)

    def mcr(pg: int, mcid: int) -> bytes:
        return b"<< /Type /MCR /Pg %d 0 R /MCID %d >>" % (pg, mcid)

    return simple_file([
        (1, catalog(b" /MarkInfo << /Marked true >> /StructTreeRoot 10 0 R /Lang (en-US)")),
        (2, pages([3, 5])),
        (3, page(contents=4, resources=False, extra=resources + b" /StructParents 0")),
        (4, stream(b"", first)),
        (5, page(contents=6, resources=False, extra=resources + b" /StructParents 1")),
        (6, stream(b"", second)),
        (7, HELVETICA),
        (9, b"<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>"),
        (10, b"<< /Type /StructTreeRoot /K [11 0 R] /Namespaces [9 0 R] "
             b"/ParentTree << /Nums [0 [12 0 R 13 0 R 14 0 R] 1 [13 0 R 14 0 R 15 0 R]] >> /ParentTreeNextKey 2 >>"),
        (11, elem(b"Document", b"/K [12 0 R 13 0 R 14 0 R 15 0 R]", parent=10)),
        (12, elem(b"P", b"/Pg 3 0 R /K 0")),
        (13, elem(b"Span", b"/ActualText (Drucker) /K [%s %s]" % (mcr(3, 1), mcr(5, 0)))),
        (14, elem(b"Figure", b"/Alt (Two stars) /K [%s %s]" % (mcr(3, 2), mcr(5, 1)))),
        (15, elem(b"P", b"/Pg 5 0 R /K 2")),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_text_tagged_spanning_image() -> bytes:
    """14.7.5.2 marked-content items on two pages, 14.8.2.5 logical content order and 14.9.4 element-level ActualText whose
    element's first content item shows no glyph. A PDF 2.0 tagged file of two pages: Document > [P (page 1 MCID 0, "Before"),
    Span /ActualText (ACME Corp) over MCRs page 1 MCID 1 (a 2 x 2 black and grey inline image with its /L, the logo, the
    last thing on page 1) and page 2 MCID 0 ("ACME", the first line of page 2), P (page 2 MCID 1, "After")]. The Span's
    content starts on page 1 but shows its first glyph on page 2, so its replacement belongs there, once."""
    def line(tag: bytes, mcid: int, y: int, text: bytes) -> bytes:
        return b"/%s <</MCID %d>> BDC BT /F1 12 Tf 72 %d Td (%s) Tj ET EMC" % (tag, mcid, y, text)

    logo = b"/Span <</MCID 1>> BDC q 40 0 0 40 72 630 cm BI /W 2 /H 2 /CS /G /BPC 8 /L 4 ID \x00\x80\x80\x00 EI Q EMC"
    first = b"\n".join([line(b"P", 0, 700, b"Before"), logo])
    second = b"\n".join([line(b"Span", 0, 700, b"ACME"), line(b"P", 1, 680, b"After")])
    resources = b" /Resources << /Font << /F1 7 0 R >> >>"
    ns = b"/NS 9 0 R"
    id0 = file_id("text-tagged-spanning-image").hex().encode()

    def elem(s: bytes, extra: bytes, parent: int = 11) -> bytes:
        return b"<< /Type /StructElem /S /%s /P %d 0 R %s %s >>" % (s, parent, ns, extra)

    def mcr(pg: int, mcid: int) -> bytes:
        return b"<< /Type /MCR /Pg %d 0 R /MCID %d >>" % (pg, mcid)

    return simple_file([
        (1, catalog(b" /MarkInfo << /Marked true >> /StructTreeRoot 10 0 R /Lang (en-US)")),
        (2, pages([3, 5])),
        (3, page(contents=4, resources=False, extra=resources + b" /StructParents 0")),
        (4, stream(b"", first)),
        (5, page(contents=6, resources=False, extra=resources + b" /StructParents 1")),
        (6, stream(b"", second)),
        (7, HELVETICA),
        (9, b"<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>"),
        (10, b"<< /Type /StructTreeRoot /K [11 0 R] /Namespaces [9 0 R] "
             b"/ParentTree << /Nums [0 [12 0 R 13 0 R] 1 [13 0 R 14 0 R]] >> /ParentTreeNextKey 2 >>"),
        (11, elem(b"Document", b"/K [12 0 R 13 0 R 14 0 R]", parent=10)),
        (12, elem(b"P", b"/Pg 3 0 R /K 0")),
        (13, elem(b"Span", b"/ActualText (ACME Corp) /K [%s %s]" % (mcr(3, 1), mcr(5, 0)))),
        (14, elem(b"P", b"/Pg 5 0 R /K 1")),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_text_cid_identity_v() -> bytes:
    """9.7.4.1 Table 115 (CIDToGIDMap stream, DW2, W2), 9.7.4.3 (W2 in both forms, DW2 fallback, v.x = w0/2), 9.7.5.2
    Identity-V. The map covers CIDs 0 to 0x22 (0x21 -> 1, 0x22 -> 2); CID 0x23 is past its end and shows CID 0's glyph."""
    gid_map = bytearray(2 * 0x23)
    gid_map[2 * 0x21:2 * 0x21 + 2] = b"\x00\x01"
    gid_map[2 * 0x22:2 * 0x22 + 2] = b"\x00\x02"
    tu = to_unicode(b"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n",
                    b"3 beginbfchar\n<0021> <0048>\n<0022> <0049>\n<0023> <0020>\nendbfchar\n")
    return cid_file(b"/Identity-V", b"/CIDToGIDMap 10 0 R /DW2 [900 -1100] /W2 [33 [-1200 400 880] 34 34 -900 200 880]",
                    [b"\x00\x21\x00\x22\x00\x23"], tu, [(10, stream(b"", bytes(gid_map)))], origin=b"300 700")


def gen_text_cid_embedded_cmap() -> bytes:
    """9.7.5.3 Table 118, 9.7.5.4, 9.7.6.2, 9.7.6.3, Adobe TN 5014 §5.4 and §7: an embedded CMap stream whose UseCMap is
    another embedded CMap stream (in-file usecmap names it too). The parent has a mixed codespace (1-byte <00>-<7F>,
    2-byte <8140>-<9FFC>), a cidrange and a cidchar; the child adds one cidchar. <8210> is invalid by the per-byte
    rule (its second byte is below 0x40) and consumes two bytes, showing CID 0."""
    parent = cmap_stream(b"Broadside-Parent-H",
                         b"2 begincodespacerange\n<00> <7F>\n<8140> <9FFC>\nendcodespacerange\n"
                         b"1 begincidrange\n<48> <49> 1\nendcidrange\n"
                         b"1 begincidchar\n<8140> 1\nendcidchar\n")
    child = cmap_stream(b"Broadside-Child-H", b"/Broadside-Parent-H usecmap\n1 begincidchar\n<8141> 2\nendcidchar\n",
                        extra=b" /UseCMap 11 0 R")
    tu = to_unicode(b"2 begincodespacerange\n<00> <7F>\n<8140> <9FFC>\nendcodespacerange\n",
                    b"4 beginbfchar\n<48> <0048>\n<49> <0049>\n<8140> <0048>\n<8141> <0049>\nendbfchar\n")
    return cid_file(b"10 0 R", b"/CIDToGIDMap /Identity /W [1 [800 400]]",
                    [b"(HI)", b"\x81\x41\x81\x40", b"\x82\x10"], tu, [(10, child), (11, parent)])


def cff_real(text: bytes) -> bytes:
    """TN 5176 Table 5: a real DICT operand from its decimal text (digits, '.', '-')."""
    nibbles = [{ord("."): 0xA, ord("-"): 0xE}.get(c, c - 0x30) for c in text] + [0xF]
    if len(nibbles) % 2:
        nibbles.append(0xF)
    return b"\x1e" + bytes((nibbles[i] << 4) | nibbles[i + 1] for i in range(0, len(nibbles), 2))


def minimal_cid_cff() -> bytes:
    """A CID-keyed CFF font (TN 5176 sections 18-19) for Adobe-Japan1-2: ROS first in the Top DICT, Top FontMatrix
    [1 0 0 1 0 0] and FontMatrix [0.001 0 0 0.001 0 0] in each of two Font DICTs (TN 5014 p.25: concatenated), a format 0
    charset that is not the identity (GID 1-3 are CIDs 264, 3284, 3722), and a format 3 FDSelect (GID 0-1 FD 0, GID 2-3
    FD 1). FD 0: nominalWidthX 100, no subrs. FD 1: nominalWidthX 200, one local subr (called with the bias 107).

    Outlines, in glyph space (1000 units per em):
      GID 1 (CID 264, FD 0)   M 50,0 L 450,0 L 450,700 L 50,700 Z  (width 100 + 400)
      GID 2 (CID 3284, FD 1)  M 100,0 L 900,0 L 900,800 L 100,800 Z M 200,100 L 200,700 L 800,700 L 800,100 Z
                              (outer box in the FD 1 local subr, inner counter in global subr 0; width 200 + 800)
      GID 3 (CID 3722, FD 1)  M 100,0 L 900,0 L 900,800 L 100,800 Z  (the local subr alone; width 200 + 800)"""
    strings = [b"Adobe", b"Japan1", b"BroadsideCID-Minimal-FD0", b"BroadsideCID-Minimal-FD1"]
    glyphs = [
        t2("endchar"),
        t2(400, 50, 0, "rmoveto", 400, 0, "rlineto", 0, 700, "rlineto", -400, 0, "rlineto", "endchar"),
        t2(800, 100, 0, "rmoveto", -107, "callsubr", -107, "callgsubr", "endchar"),
        t2(800, 100, 0, "rmoveto", -107, "callsubr", "endchar"),
    ]
    local_subrs = [t2(800, 0, "rlineto", 0, 800, "rlineto", -800, 0, "rlineto", "return")]
    global_subrs = [t2(100, -700, "rmoveto", 0, 600, "rlineto", 600, 0, "rlineto", 0, -600, "rlineto", "return")]
    charset = b"\x00" + struct.pack(">HHH", 264, 3284, 3722)
    fd_select = b"\x03" + struct.pack(">HHBHBH", 2, 0, 0, 2, 1, len(glyphs))
    char_strings = cff_index(glyphs)
    thousandth = cff_real(b".001") + b"\x8b\x8b" + cff_real(b".001") + b"\x8b\x8b\x0c\x07"
    privates = [cff_dict_int(100) + b"\x15",
                cff_dict_int(200) + b"\x15" + cff_dict_int(len(cff_dict_int(200) + b"\x15") + 6) + b"\x13"]
    tails = [privates[0], privates[1] + cff_index(local_subrs)]

    def font_dict(fd: int, private_off: int) -> bytes:
        # FontName (12 38), FontMatrix (12 7), Private (size, offset) (TN 5176 section 18).
        return (cff_dict_int(393 + fd) + b"\x0c\x26" + thousandth
                + cff_dict_int(len(privates[fd])) + cff_dict_int(private_off) + b"\x12")

    def top(charset_off: int, char_strings_off: int, fd_array_off: int, fd_select_off: int) -> bytes:
        return (cff_dict_int(391) + cff_dict_int(392) + cff_dict_int(2) + b"\x0c\x1e"  # ROS
                + b"\x8c\x8b\x8b\x8c\x8b\x8b\x0c\x07"  # FontMatrix [1 0 0 1 0 0]
                + cff_dict_int(charset_off) + b"\x0f" + cff_dict_int(char_strings_off) + b"\x11"
                + cff_dict_int(fd_array_off) + b"\x0c\x24" + cff_dict_int(fd_select_off) + b"\x0c\x25")

    head = b"\x01\x00\x04\x04" + cff_index([b"BroadsideCID-Minimal"])
    top_len = len(cff_index([top(0, 0, 0, 0)]))
    body = cff_index(strings) + cff_index(global_subrs)
    charset_off = len(head) + top_len + len(body)
    fd_select_off = charset_off + len(charset)
    char_strings_off = fd_select_off + len(fd_select)
    fd_array_off = char_strings_off + len(char_strings)
    fd_array_len = len(cff_index([font_dict(0, 0), font_dict(1, 0)]))
    private0 = fd_array_off + fd_array_len
    private1 = private0 + len(tails[0])
    fd_array = cff_index([font_dict(0, private0), font_dict(1, private1)])
    assert len(fd_array) == fd_array_len
    top_dict = cff_index([top(charset_off, char_strings_off, fd_array_off, fd_select_off)])
    assert len(top_dict) == top_len
    return head + top_dict + body + charset + fd_select + char_strings + fd_array + tails[0] + tails[1]


def gen_text_cidcff_predefined_cmap() -> bytes:
    """9.7.4.2 (CIDFontType0 with a CID-keyed CFF: CID -> GID through the charset), 9.7.5.2 Table 116 (the predefined
    CMap 90ms-RKSJ-H, mixed 1- and 2-byte Shift-JIS codes), 9.9 Table 124 (FontFile3 /CIDFontType0C), TN 5176 sections
    18-19. The string <41 93FA 967B> is one 1-byte and two 2-byte codes, CIDs 264, 3284 and 3722 in 90ms-RKSJ-H
    (Adobe-Japan1 cid2code.txt), Unicode A 日 本 through Adobe-Japan1-UCS2. No ToUnicode. Outlines in minimal_cid_cff()."""
    font = minimal_cid_cff()
    content = b"BT /F1 24 Tf 72 700 Td <4193FA967B> Tj ET"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>" % LETTER),
        (4, stream(b"", content)),
        (5, b"<< /Type /Font /Subtype /Type0 /BaseFont /BroadsideCID-Minimal-90ms-RKSJ-H /Encoding /90ms-RKSJ-H "
            b"/DescendantFonts [6 0 R] >>"),
        (6, b"<< /Type /Font /Subtype /CIDFontType0 /BaseFont /BroadsideCID-Minimal "
            b"/CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 2 >> /FontDescriptor 7 0 R "
            b"/DW 1000 /W [264 [500]] >>"),
        (7, b"<< /Type /FontDescriptor /FontName /BroadsideCID-Minimal /Flags 4 /FontBBox [0 0 900 800] /ItalicAngle 0 "
            b"/Ascent 880 /Descent -120 /CapHeight 700 /StemV 80 /FontFile3 8 0 R >>"),
        (8, stream(b"/Subtype /CIDFontType0C", font)),
    ], binary=True)


def gen_text_cid_nonembedded() -> bytes:
    """9.7.4 (a CIDFontType0 that is not embedded: no FontFile entry), 9.7.5.2 Table 116 (the predefined CMap
    UniJIS-UTF16-H: codes are UTF-16BE), 9.7.6.2, 9.8 (the descriptor of a non-embedded CIDFont) and 9.10.2 (Unicode
    through the Adobe-Japan1 collection). Shows <304230443046 65E5672C8A9E>: the kana A I U and the kanji NICHI HON GO;
    a reader draws them with a substitute font found by name or by collection. No ToUnicode, no W (DW 1000)."""
    content = b"BT /F1 24 Tf 72 700 Td <30423044304665E5672C8A9E> Tj ET"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>" % LETTER),
        (4, stream(b"", content)),
        (5, b"<< /Type /Font /Subtype /Type0 /BaseFont /KozMinPr6N-Regular-UniJIS-UTF16-H /Encoding /UniJIS-UTF16-H "
            b"/DescendantFonts [6 0 R] >>"),
        (6, b"<< /Type /Font /Subtype /CIDFontType0 /BaseFont /KozMinPr6N-Regular "
            b"/CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 6 >> /FontDescriptor 7 0 R /DW 1000 >>"),
        (7, b"<< /Type /FontDescriptor /FontName /KozMinPr6N-Regular /Flags 4 /FontBBox [-437 -340 1147 1317] "
            b"/ItalicAngle 0 /Ascent 880 /Descent -120 /CapHeight 742 /StemV 80 >>"),
    ])


def gen_text_tounicode_bf() -> bytes:
    """9.10.3 ToUnicode CMap destinations: a bfchar to one character and one to a surrogate pair (U+1F600 as <D83DDE00>), a
    bfrange with an array (a two-letter ligature) and a bfrange with a string incremented per code. Identity-H over the
    CIDFontType2 of cid_file(); CIDs 3-6 have no glyph (CID 0's), which does not matter to their text. Shows
    <000100020003000400050006>: H, fi (two letters), U+1F600, A, B, C."""
    tu = to_unicode(b"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n",
                    b"2 beginbfchar\n<0001> <0048>\n<0003> <D83DDE00>\nendbfchar\n"
                    b"2 beginbfrange\n<0002> <0002> [<00660069>]\n<0004> <0006> <0041>\nendbfrange\n")
    return cid_file(b"/Identity-H", b"/CIDToGIDMap /Identity /DW 600",
                    [b"\x00\x01\x00\x02\x00\x03\x00\x04\x00\x05\x00\x06"], tu)


def gen_text_glyph_names() -> bytes:
    """9.10.2 (second method) with the Adobe Glyph List specification's algorithm: non-embedded Helvetica whose Differences
    give codes 1-6 the names H.sc (suffix dropped), uni0049, f_i (two components, not U+FB01), u1F600, uni00410042 (two
    groups) and Lcommaaccent (in the list). No widths (9.6.2.2): the AFM has none of the names but the last."""
    enc = (b"/Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding "
           b"/Differences [1 /H.sc /uni0049 /f_i /u1F600 /uni00410042 /Lcommaaccent] >>")
    return font_file([std14(b"Helvetica", enc)], [b"\x01\x02\x03\x04\x05\x06"])


def gen_xref_stream() -> bytes:
    f = File("1.5", binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    start = f.pos()
    rows = xref_stream_rows([(0, 0, 255), (1, f.offsets[1], 0), (1, f.offsets[2], 0), (1, f.offsets[3], 0), (1, start, 0)])
    f.add(4, stream(b"/Type /XRef /Size 5 /W [1 2 1] /Root 1 0 R", rows))
    f.raw(b"startxref\n%d\n%%%%EOF\n" % start)
    return bytes(f.buf)


def object_stream(members: list[tuple[int, bytes]]) -> bytes:
    """7.5.7 object stream body: header of 'num offset' pairs then the objects."""
    hdr = b""
    data = b""
    for num, body in members:
        hdr += b"%d %d " % (num, len(data))
        data += body + b"\n"
    return stream(b"/Type /ObjStm /N %d /First %d" % (len(members), len(hdr)), hdr + data)


def gen_object_stream() -> bytes:
    f = File("1.5", binary=True)
    f.add(4, object_stream([(1, catalog()), (2, pages()), (3, page())]))
    start = f.pos()
    rows = xref_stream_rows([(0, 0, 255), (2, 4, 0), (2, 4, 1), (2, 4, 2), (1, f.offsets[4], 0), (1, start, 0)])
    f.add(5, stream(b"/Type /XRef /Size 6 /W [1 2 1] /Root 1 0 R", rows))
    f.raw(b"startxref\n%d\n%%%%EOF\n" % start)
    return bytes(f.buf)


def gen_incremental_update() -> bytes:
    base = gen_empty_page()
    prev = int(base[base.rindex(b"startxref\n") + 10:].split()[0])
    out = bytearray(base)
    off3 = len(out)
    out += obj(3, page(mediabox=A4))
    start = len(out)
    out += b"xref\n3 1\n%010d 00000 n \n" % off3
    out += b"trailer\n<< /Size 4 /Root 1 0 R /Prev %d >>\n" % prev
    out += b"startxref\n%d\n%%%%EOF\n" % start
    return bytes(out)


def gen_hybrid_xref() -> bytes:
    """7.5.8.4: objects 1-3 in the classic table; the /Info dictionary (4) lives in
    an object stream (5) that only the cross-reference stream (6) knows about.
    The main table lists 4-6 as free, as in the example in 7.5.8.4. The main
    section and the update section each end with startxref and %%EOF (7.5.6)."""
    f = File("1.5", binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    main = f.pos()
    f.raw(xref_table(f.offsets, 7, b"<< /Size 7 /Root 1 0 R >>"))
    # 7.5.6: each trailer is terminated by its own %%EOF; the example in 7.5.8.4 ends the main section so too.
    f.raw(b"startxref\n%d\n%%%%EOF\n" % main)
    f.add(5, object_stream([(4, b"<< /Title (hybrid) >>")]))
    xs = f.pos()
    rows = xref_stream_rows([(2, 5, 0), (1, f.offsets[5], 0), (1, xs, 0)])
    f.add(6, stream(b"/Type /XRef /Size 7 /Index [4 3] /W [1 2 1]", rows))
    start = f.pos()
    f.raw(b"xref\n0 0\ntrailer\n<< /Size 7 /Root 1 0 R /Info 4 0 R /Prev %d /XRefStm %d >>\n" % (main, xs))
    f.raw(b"startxref\n%d\n%%%%EOF\n" % start)
    return bytes(f.buf)


def gen_flate_stream() -> bytes:
    return text_file(stream(b"/Filter /FlateDecode", flate(text_content(b"FlateDecode"))), binary=True)


def gen_lzw_stream() -> bytes:
    return text_file(stream(b"/Filter /LZWDecode", lzw_encode(text_content(b"LZWDecode"))), binary=True)


def gen_ascii85_stream() -> bytes:
    return text_file(stream(b"/Filter /ASCII85Decode", ascii85_encode(text_content(b"ASCII85Decode"))))


def gen_asciihex_stream() -> bytes:
    return text_file(stream(b"/Filter /ASCIIHexDecode", asciihex_encode(text_content(b"ASCIIHexDecode"))))


def gen_runlength_stream() -> bytes:
    content = text_content(b"RunLengthDecode") + b" " * 10  # a run so the filter has something to do
    return text_file(stream(b"/Filter /RunLengthDecode", runlength_encode(content)))


def gen_filter_chain() -> bytes:
    data = ascii85_encode(flate(text_content(b"ASCII85 then Flate")))
    return text_file(stream(b"/Filter [/ASCII85Decode /FlateDecode]", data))


def gen_png_predictor() -> bytes:
    f = File("1.5", binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    start = f.pos()
    rows = [struct.pack(">BHB", *e) for e in
            [(0, 0, 255), (1, f.offsets[1], 0), (1, f.offsets[2], 0), (1, f.offsets[3], 0), (1, start, 0)]]
    data = flate(png_up_predict(rows))
    f.add(4, stream(b"/Type /XRef /Size 5 /W [1 2 1] /Root 1 0 R /Filter /FlateDecode "
                    b"/DecodeParms << /Predictor 12 /Columns 4 >>", data))
    f.raw(b"startxref\n%d\n%%%%EOF\n" % start)
    return bytes(f.buf)


PERMISSIONS = -4  # all permission bits set, reserved bits 1-2 clear (Table 22)
OWNER_PASSWORD = b"owner"
USER_PASSWORD = b""
USER_PASSWORD_R6 = "p\u00e4sswort".encode("utf-8")  # SASLprep leaves it unchanged (NFKC, nothing to map)
USER_PASSWORD_LEGACY = b"caf\xe9"  # "cafe" with e-acute, PDFDocEncoding


def encrypted_file(name: str, version: str, label: bytes, encrypt_dict, encrypt_stream) -> bytes:
    """Shared layout: text page whose content stream (object 4) is encrypted."""
    id0 = file_id(name)
    f = File(version, binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page(contents=4, font=5))
    f.add(4, stream(b"", encrypt_stream(4, 0, text_content(label))))
    f.add(5, HELVETICA)
    f.add(6, encrypt_dict)
    return f.finish_classic(b"<< /Size 7 /Root 1 0 R /Encrypt 6 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


def gen_encrypted_legacy(name: str, r: int, label: bytes, n: int | None = None, rehash_first_n: bool = False,
                         omit_length: bool = False) -> bytes:
    """Standard security handler R2-R4. ``omit_length`` drops /Length although the key is longer than the 40-bit default
    (7.6.2 Table 20: "Default value: 40"), the defect of ``encrypted-rc4-length-missing.pdf``."""
    id0 = file_id(name)
    n = n or (5 if r == 2 else 16)
    o = legacy_o_entry(OWNER_PASSWORD, USER_PASSWORD, r, n, rehash_first_n)
    key = legacy_file_key(USER_PASSWORD, o, PERMISSIONS, id0, r, n)
    u = legacy_u_entry(key, id0, r)
    aes = r == 4
    common = b"<< /Filter /Standard /R %d /Length %d /P %d /O <%s> /U <%s>" % (
        r, n * 8, PERMISSIONS, o.hex().encode(), u.hex().encode())
    if omit_length:
        common = common.replace(b" /Length %d" % (n * 8), b"")
    if r == 2:
        enc = common + b" /V 1 >>"
        version = "1.1"
    elif r == 3:
        enc = common + b" /V 2 >>"
        version = "1.4"
    else:
        enc = common + b" /V 4 /CF << /StdCF << /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >> /StmF /StdCF /StrF /StdCF >>"
        version = "1.6"

    def encrypt(num: int, gen: int, data: bytes) -> bytes:
        k = object_key(key, num, gen, aes)
        if aes:
            iv = fixed_bytes("%s:iv:%d" % (name, num), 16)
            return iv + aes_cbc_encrypt(k, iv, data, pad=True)
        return rc4(k, data)

    return encrypted_file(name, version, label, enc, encrypt)


def gen_encrypted_aes_256(name: str = "encrypted-aes-256") -> bytes:
    key = fixed_bytes(name + ":file-key", 32)
    uvs, uks = fixed_bytes(name + ":user-salts", 16)[:8], fixed_bytes(name + ":user-salts", 16)[8:]
    ovs, oks = fixed_bytes(name + ":owner-salts", 16)[:8], fixed_bytes(name + ":owner-salts", 16)[8:]
    # Algorithm 8
    u = hash_2b(USER_PASSWORD + uvs, USER_PASSWORD, b"") + uvs + uks
    ue = aes_cbc_encrypt(hash_2b(USER_PASSWORD + uks, USER_PASSWORD, b""), bytes(16), key, pad=False)
    # Algorithm 9
    o = hash_2b(OWNER_PASSWORD + ovs + u, OWNER_PASSWORD, u) + ovs + oks
    oe = aes_cbc_encrypt(hash_2b(OWNER_PASSWORD + oks + u, OWNER_PASSWORD, u), bytes(16), key, pad=False)
    # Algorithm 10
    perms_block = struct.pack("<q", PERMISSIONS) + b"Tadb" + fixed_bytes(name + ":perms", 4)
    perms = aes_ecb_encrypt_block(key, perms_block)
    enc = (b"<< /Filter /Standard /V 5 /R 6 /Length 256 /P %d /O <%s> /U <%s> /OE <%s> /UE <%s> /Perms <%s> "
           b"/CF << /StdCF << /CFM /AESV3 /AuthEvent /DocOpen /Length 32 >> >> /StmF /StdCF /StrF /StdCF >>" % (
               PERMISSIONS, o.hex().encode(), u.hex().encode(), oe.hex().encode(), ue.hex().encode(),
               perms.hex().encode()))

    def encrypt(num: int, gen: int, data: bytes) -> bytes:  # Algorithm 1.A
        iv = fixed_bytes("%s:iv:%d" % (name, num), 16)
        return iv + aes_cbc_encrypt(key, iv, data, pad=True)

    return encrypted_file(name, "2.0", b"AES-256 (R6)", enc, encrypt)


def r6_entries(name: str, key: bytes, user_pw: bytes, owner_pw: bytes, p: int,
               encrypt_metadata: bool = True) -> bytes:
    """7.6.4.4.7-7.6.4.4.9 Algorithms 8-10: the /O /U /OE /UE /Perms entries of revisions 6 and 7."""
    uvs, uks = fixed_bytes(name + ":user-salts", 16)[:8], fixed_bytes(name + ":user-salts", 16)[8:]
    ovs, oks = fixed_bytes(name + ":owner-salts", 16)[:8], fixed_bytes(name + ":owner-salts", 16)[8:]
    u = hash_2b(user_pw + uvs, user_pw, b"") + uvs + uks
    ue = aes_cbc_encrypt(hash_2b(user_pw + uks, user_pw, b""), bytes(16), key, pad=False)
    o = hash_2b(owner_pw + ovs + u, owner_pw, u) + ovs + oks
    oe = aes_cbc_encrypt(hash_2b(owner_pw + oks + u, owner_pw, u), bytes(16), key, pad=False)
    perms_block = struct.pack("<q", p) + (b"T" if encrypt_metadata else b"F") + b"adb" + fixed_bytes(name + ":perms", 4)
    perms = aes_ecb_encrypt_block(key, perms_block)
    return b"/P %d /O <%s> /U <%s> /OE <%s> /UE <%s> /Perms <%s>" % (
        p, o.hex().encode(), u.hex().encode(), oe.hex().encode(), ue.hex().encode(), perms.hex().encode())


def aes256_encryptor(name: str, key: bytes):
    """7.6.3.3 Algorithm 1.A; ``label`` keeps every IV of the file distinct."""
    def encrypt(num: int, label: str, data: bytes) -> bytes:
        iv = fixed_bytes("%s:iv:%d:%s" % (name, num, label), 16)
        return iv + aes_cbc_encrypt(key, iv, data, pad=True)
    return encrypt


def hex_string(data: bytes) -> bytes:
    return b"<" + data.hex().encode() + b">"


def extensions(level: int, revision: bytes, url: bytes, encrypt, num: int = 1) -> bytes:
    """7.12 developer extensions dictionary under the ISO_ prefix; its strings are encrypted (ISO/TS 32004 4 NOTE)."""
    return (b" /Extensions << /ISO_ [<< /Type /DeveloperExtensions /BaseVersion /2.0 /ExtensionLevel %d"
            b" /ExtensionRevision %s /URL %s >>] >>" % (
                level, hex_string(encrypt(num, "rev", revision)), hex_string(encrypt(num, "url", url))))


def gen_encrypted_aes_gcm(name: str = "encrypted-aes-gcm") -> bytes:
    """ISO/TS 32003: V 6, R 7, crypt filter /StdCF with /CFM /AESV4 (AES-256-GCM: 12-byte IV, ciphertext,
    16-byte tag, no AAD), the revision 6 password algorithms, the 32003 extension declared in the catalog,
    and an encrypted Info string."""
    key = fixed_bytes(name + ":file-key", 32)

    def encrypt(num: int, label: str, data: bytes) -> bytes:
        iv = fixed_bytes("%s:iv:%d:%s" % (name, num, label), 12)  # never reused under the one key
        ciphertext, tag = gcm_encrypt(key, iv, data)
        return iv + ciphertext + tag

    enc = (b"<< /Filter /Standard /V 6 /R 7 /Length 256 " + r6_entries(name, key, USER_PASSWORD, OWNER_PASSWORD, PERMISSIONS)
           + b" /CF << /StdCF << /CFM /AESV4 /AuthEvent /DocOpen /Length 32 >> >> /StmF /StdCF /StrF /StdCF >>")
    id0 = file_id(name)
    f = File("2.0", binary=True)
    f.add(1, catalog(extensions(32003, b":2023", b"https://www.iso.org/standard/45876.html", encrypt)))
    f.add(2, pages())
    f.add(3, page(contents=4, font=5))
    f.add(4, stream(b"", encrypt(4, "stream", text_content(b"AES-256-GCM (R7)"))))
    f.add(5, HELVETICA)
    f.add(6, enc)
    f.add(7, b"<< /Title %s >>" % hex_string(encrypt(7, "title", b"AES-GCM")))
    return f.finish_classic(b"<< /Size 8 /Root 1 0 R /Info 7 0 R /Encrypt 6 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


def gen_encrypted_embedded_file_open(name: str = "encrypted-embedded-file-open") -> bytes:
    """7.6.5 Table 25 AuthEvent /EFOpen: R6 (V 5, AES-256) with user password "p\u00e4sswort", StmF and StrF
    /Identity, and EFF naming /StdCF whose AuthEvent is /EFOpen. Only the embedded file (object 7, unfiltered,
    7.11.4) is encrypted: the document opens without the user password, which is needed for the attachment."""
    key = fixed_bytes(name + ":file-key", 32)
    encrypt = aes256_encryptor(name, key)
    enc = (b"<< /Filter /Standard /V 5 /R 6 /Length 256 " + r6_entries(name, key, USER_PASSWORD_R6, OWNER_PASSWORD, PERMISSIONS)
           + b" /CF << /StdCF << /CFM /AESV3 /AuthEvent /EFOpen /Length 32 >> >> /StmF /Identity /StrF /Identity /EFF /StdCF >>")
    id0 = file_id(name)
    f = File("2.0", binary=True)
    f.add(1, catalog(b" /Names << /EmbeddedFiles << /Names [(secret.txt) 6 0 R] >> >>"))
    f.add(2, pages())
    f.add(3, page(contents=4, font=5))
    f.add(4, stream(b"", text_content(b"Attachment needs a password")))
    f.add(5, HELVETICA)
    f.add(6, b"<< /Type /Filespec /F (secret.txt) /UF (secret.txt) /EF << /F 7 0 R /UF 7 0 R >> >>")
    f.add(7, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain", encrypt(7, "file", b"Embedded secret")))
    f.add(8, enc)
    return f.finish_classic(b"<< /Size 9 /Root 1 0 R /Encrypt 8 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


def gen_encrypted_user_password(name: str = "encrypted-user-password") -> bytes:
    """R6 (V 5, AES-256) with a non-ASCII user password, prepared with SASLprep and UTF-8 (7.6.4.1), and
    restricted user permissions: P -3372 grants printing (bit 3) and copying (bit 5) only (Table 22)."""
    key = fixed_bytes(name + ":file-key", 32)
    encrypt = aes256_encryptor(name, key)
    enc = (b"<< /Filter /Standard /V 5 /R 6 /Length 256 " + r6_entries(name, key, USER_PASSWORD_R6, OWNER_PASSWORD, -3372)
           + b" /CF << /StdCF << /CFM /AESV3 /AuthEvent /DocOpen /Length 32 >> >> /StmF /StdCF /StrF /StdCF >>")
    id0 = file_id(name)
    f = File("2.0", binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page(contents=4, font=5))
    f.add(4, stream(b"", encrypt(4, "stream", text_content(b"User password (R6)"))))
    f.add(5, HELVETICA)
    f.add(6, enc)
    f.add(7, b"<< /Title %s >>" % hex_string(encrypt(7, "title", b"Protected")))
    return f.finish_classic(b"<< /Size 8 /Root 1 0 R /Info 7 0 R /Encrypt 6 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


def gen_encrypted_empty_owner_password(name: str = "encrypted-empty-owner-password") -> bytes:
    """R6 (V 5, AES-256) whose owner password is empty and whose user password is ``user`` (7.6.4.4.7-7.6.4.4.9
    Algorithms 8-10 with an empty owner password string): opening without a password authenticates as the owner
    (7.6.4.3.3 Algorithm 2.A tries the owner password first). The case of pdf.js's pr6531_2.pdf."""
    key = fixed_bytes(name + ":file-key", 32)
    encrypt = aes256_encryptor(name, key)
    enc = (b"<< /Filter /Standard /V 5 /R 6 /Length 256 " + r6_entries(name, key, b"user", b"", PERMISSIONS)
           + b" /CF << /StdCF << /CFM /AESV3 /AuthEvent /DocOpen /Length 32 >> >> /StmF /StdCF /StrF /StdCF >>")
    id0 = file_id(name)
    f = File("2.0", binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page(contents=4, font=5))
    f.add(4, stream(b"", encrypt(4, "stream", text_content(b"Empty owner password (R6)"))))
    f.add(5, HELVETICA)
    f.add(6, enc)
    return f.finish_classic(b"<< /Size 7 /Root 1 0 R /Encrypt 6 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


def gen_encrypted_rc4_user_password(name: str = "encrypted-rc4-user-password") -> bytes:
    """R3 (V 2, 128-bit RC4) with the user password ``caf\xe9`` in PDFDocEncoding (7.6.4.3.2 step a) and an
    encrypted Info string: Algorithms 2, 5, 6 and 7 with a non-empty user password."""
    id0 = file_id(name)
    n = 16
    o = legacy_o_entry(OWNER_PASSWORD, USER_PASSWORD_LEGACY, 3, n)
    key = legacy_file_key(USER_PASSWORD_LEGACY, o, PERMISSIONS, id0, 3, n)
    u = legacy_u_entry(key, id0, 3)
    f = File("1.4", binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page(contents=4, font=5))
    f.add(4, stream(b"", rc4(object_key(key, 4, 0, False), text_content(b"User password (R3)"))))
    f.add(5, HELVETICA)
    f.add(6, b"<< /Filter /Standard /V 2 /R 3 /Length 128 /P %d /O <%s> /U <%s> >>" % (
        PERMISSIONS, o.hex().encode(), u.hex().encode()))
    f.add(7, b"<< /Title %s >>" % hex_string(rc4(object_key(key, 7, 0, False), b"Protected")))
    return f.finish_classic(b"<< /Size 8 /Root 1 0 R /Info 7 0 R /Encrypt 6 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


def gen_encrypted_crypt_filters(name: str = "encrypted-crypt-filters") -> bytes:
    """R4 (V 4) crypt filters (7.6.6, 7.4.10): StmF and StrF /StdCF (AESV2), /EncryptMetadata false (the
    metadata stream is plaintext and Algorithm 2 step f appends FF FF FF FF), a content stream with
    /Filter /Crypt /Name /Identity left unencrypted, one with /Name /StdCF (Algorithm 1 object key, as
    qpdf and poppler read it), and an encrypted Info string."""
    id0 = file_id(name)
    n = 16
    o = legacy_o_entry(OWNER_PASSWORD, USER_PASSWORD, 4, n)
    key = legacy_file_key(USER_PASSWORD, o, PERMISSIONS, id0, 4, n, encrypt_metadata=False)
    u = legacy_u_entry(key, id0, 4)

    def encrypt(num: int, label: str, data: bytes) -> bytes:
        iv = fixed_bytes("%s:iv:%d:%s" % (name, num, label), 16)
        return iv + aes_cbc_encrypt(object_key(key, num, 0, True), iv, data, pad=True)

    def text(y: int, label: bytes) -> bytes:
        return b"BT /F1 24 Tf 72 %d Td (%s) Tj ET" % (y, label)

    f = File("1.6", binary=True)
    f.add(1, catalog(b" /Metadata 8 0 R"))
    f.add(2, pages())
    f.add(3, page(contents=None, font=5, extra=b" /Contents [4 0 R 7 0 R 10 0 R]"))
    f.add(4, stream(b"", encrypt(4, "stream", text(700, b"StmF StdCF"))))
    f.add(5, HELVETICA)
    f.add(6, b"<< /Filter /Standard /V 4 /R 4 /Length 128 /P %d /O <%s> /U <%s> /EncryptMetadata false"
             b" /CF << /StdCF << /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >> /StmF /StdCF /StrF /StdCF >>" % (
                 PERMISSIONS, o.hex().encode(), u.hex().encode()))
    f.add(7, stream(b"/Filter /Crypt /DecodeParms << /Type /CryptFilterDecodeParms /Name /Identity >>", text(660, b"Identity crypt filter")))
    f.add(8, stream(b"/Type /Metadata /Subtype /XML", XMP))
    f.add(9, b"<< /Title %s >>" % hex_string(encrypt(9, "title", b"Crypt filters")))
    f.add(10, stream(b"/Filter /Crypt /DecodeParms << /Type /CryptFilterDecodeParms /Name /StdCF >>", encrypt(10, "stream", text(620, b"StdCF crypt filter"))))
    return f.finish_classic(b"<< /Size 11 /Root 1 0 R /Info 9 0 R /Encrypt 6 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


CUSTOM_HANDLER_LICENSE = b"BroadsideTestLicense;rights=VIEW,PRINT,EXTRACT"


def gen_encrypted_custom_handler(name: str = "encrypted-custom-handler") -> bytes:
    """7.6.2 custom security handler: /Filter /MicrosoftIRMServices (the name Microsoft's
    rights-management handler uses, which no standard reader implements), no /R, a /PublishingLicense string standing in for the rights-management
    license a real handler decrypts (the layout Microsoft uses is not public; this is a placeholder, plain text, so
    test handlers can read the granted rights from it). /V 5 with two crypt filters (7.6.6, Table 25): /IrmCF (StmF
    and StrF, AESV3 with the file encryption key) and /AttachmentCF (AESV3 with a key of its own, which the handler
    supplies), selected by the second content stream through /Filter /Crypt (7.4.10). The handler's keys are
    fixed_bytes(name + ":file-key", 32) and fixed_bytes(name + ":attachment-key", 32)."""
    id0 = file_id(name)
    key = fixed_bytes(name + ":file-key", 32)
    attachment_key = fixed_bytes(name + ":attachment-key", 32)

    def encrypt(k: bytes, num: int, label: str, data: bytes) -> bytes:  # 7.6.3.3 Algorithm 1.A
        iv = fixed_bytes("%s:iv:%d:%s" % (name, num, label), 16)
        return iv + aes_cbc_encrypt(k, iv, data, pad=True)

    def text(y: int, label: bytes) -> bytes:
        return b"BT /F1 24 Tf 72 %d Td (%s) Tj ET" % (y, label)

    f = File("2.0", binary=True)
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page(contents=None, font=5, extra=b" /Contents [4 0 R 7 0 R]"))
    f.add(4, stream(b"", encrypt(key, 4, "stream", text(700, b"Custom security handler"))))
    f.add(5, HELVETICA)
    f.add(6, b"<< /Filter /MicrosoftIRMServices /V 5 /Length 256 /PublishingLicense %s"
             b" /CF << /IrmCF << /Type /CryptFilter /CFM /AESV3 /Length 32 >>"
             b" /AttachmentCF << /Type /CryptFilter /CFM /AESV3 /Length 32 >> >> /StmF /IrmCF /StrF /IrmCF >>"
             % hex_string(CUSTOM_HANDLER_LICENSE))
    f.add(7, stream(b"/Filter /Crypt /DecodeParms << /Type /CryptFilterDecodeParms /Name /AttachmentCF >>",
                    encrypt(attachment_key, 7, "stream", text(660, b"Second crypt filter"))))
    f.add(8, b"<< /Title %s >>" % hex_string(encrypt(key, 8, "title", b"Rights-managed")))
    return f.finish_classic(b"<< /Size 9 /Root 1 0 R /Info 8 0 R /Encrypt 6 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


MAC_TAMPER_TARGET = b"% Integrity check target: original\n"


def gen_encrypted_mac(name: str = "encrypted-mac", label: bytes = b"Integrity MAC (R6)",
                      digest_oid: str = OID_SHA256, digest=hashlib.sha256) -> bytes:
    """ISO/TS 32004: R6 (V 5) with /KDFSalt, P -4100 (bit 13 clear: a MAC token is required) and a
    standalone PDF MAC token in the trailer's /AuthCode, its /ByteRange covering the whole file except
    the token, the 32004 extension declared in the catalog. The token's digests are SHA-256 unless
    digest_oid and digest name another algorithm of Table 8."""
    key = fixed_bytes(name + ":file-key", 32)
    kdf_salt = fixed_bytes(name + ":kdf-salt", 32)
    mac_key = fixed_bytes(name + ":mac-key", 32)
    encrypt = aes256_encryptor(name, key)
    p = -4100
    enc = (b"<< /Filter /Standard /V 5 /R 6 /Length 256 " + r6_entries(name, key, USER_PASSWORD, OWNER_PASSWORD, p)
           + b" /KDFSalt <%s> /CF << /StdCF << /CFM /AESV3 /AuthEvent /DocOpen /Length 32 >> >>"
             b" /StmF /StdCF /StrF /StdCF >>" % kdf_salt.hex().encode())
    id0 = file_id(name)
    f = File("2.0", binary=True)
    f.add(1, catalog(extensions(32004, b":2024", b"https://www.iso.org/standard/45877.html", encrypt)))
    f.add(2, pages())
    f.add(3, page(contents=4, font=5))
    f.add(4, stream(b"", encrypt(4, "stream", text_content(label))))
    f.add(5, HELVETICA)
    f.add(6, enc)
    f.raw(MAC_TAMPER_TARGET)
    token_length = len(pdf_mac_token(key, kdf_salt, mac_key, bytes(digest().digest_size), digest_oid, digest))
    placeholder = b"<" + b"0" * (2 * token_length) + b">"
    range_placeholder = b"[0 0000000000 0000000000 0000000000]"
    data = bytearray(f.finish_classic(
        b"<< /Size 7 /Root 1 0 R /Encrypt 6 0 R /ID [<%s> <%s>] /AuthCode << /MACLocation /Standalone"
        b" /ByteRange %s /MAC %s >> >>" % (id0.hex().encode(), id0.hex().encode(), range_placeholder, placeholder)))
    l1 = data.index(placeholder)
    start = l1 + len(placeholder)
    byte_range = b"[0 %010d %010d %010d]" % (l1, start, len(data) - start)
    r = data.index(range_placeholder)
    data[r:r + len(range_placeholder)] = byte_range
    data_digest = digest(bytes(data[:l1]) + bytes(data[start:])).digest()
    token = pdf_mac_token(key, kdf_salt, mac_key, data_digest, digest_oid, digest)
    data[l1:start] = b"<" + token.hex().upper().encode() + b">"
    return bytes(data)


def gen_encrypted_mac_tampered() -> bytes:
    """encrypted-mac.pdf with one byte of a comment changed after the MAC was computed."""
    data = gen_encrypted_mac()
    return data.replace(MAC_TAMPER_TARGET, MAC_TAMPER_TARGET.replace(b"original", b"Original"), 1)


def gen_broken_xref_offsets() -> bytes:
    f = File()
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    return f.finish_classic(b"<< /Size 4 /Root 1 0 R >>", delta=10)


def gen_missing_endobj() -> bytes:
    f = File()
    f.add(1, catalog())
    f.add(2, pages())
    f.offsets[3] = f.pos()
    f.raw(b"3 0 obj\n" + page() + b"\n")  # no endobj
    return f.finish_classic(b"<< /Size 4 /Root 1 0 R >>")


def gen_wrong_stream_length() -> bytes:
    content = text_content(b"Length is wrong")
    return text_file(stream(b"", content, length=10))


def gen_no_xref() -> bytes:
    f = File()
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    f.raw(b"%%EOF\n")
    return bytes(f.buf)


def gen_startxref_wrong() -> bytes:
    f = File()
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    return f.finish_classic(b"<< /Size 4 /Root 1 0 R >>", startxref_delta=100)


def gen_xref_entry_beyond_size() -> bytes:
    """7.5.5 Table 15: Size is the total number of entries in the cross-reference table, so an
    entry numbered Size or more is not part of it. The table lists object 4, the trailer says 4."""
    f = File()
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    f.add(4, b"<< /Note (listed beyond Size) >>")
    start = f.pos()
    f.raw(xref_table(f.offsets, 5, b"<< /Size 4 /Root 1 0 R >>"))
    f.raw(b"startxref\n%d\n%%%%EOF\n" % start)
    return bytes(f.buf)


def gen_xref_comment() -> bytes:
    """7.5.4: a table is subsections of entries; a comment (7.2.4) is not part of it. A comment
    line sits between the subsection header and its first entry."""
    f = File()
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    start = f.pos()
    table = xref_table(f.offsets, 4, b"<< /Size 4 /Root 1 0 R >>")
    table = table.replace(b"xref\n0 4\n", b"xref\n0 4\n% written by a tool\n", 1)
    f.raw(table)
    f.raw(b"startxref\n%d\n%%%%EOF\n" % start)
    return bytes(f.buf)


def gen_xref_line_malformed() -> bytes:
    """7.5.4: every line of a table is a subsection header or an entry. A line of text sits
    between the entries of object 2 and object 3."""
    f = File()
    f.add(1, catalog())
    f.add(2, pages())
    f.add(3, page())
    start = f.pos()
    table = xref_table(f.offsets, 4, b"<< /Size 4 /Root 1 0 R >>")
    marker = b"%010d 00000 n \n" % f.offsets[3]
    table = table.replace(marker, b"not an entry\n" + marker, 1)
    f.raw(table)
    f.raw(b"startxref\n%d\n%%%%EOF\n" % start)
    return bytes(f.buf)


def gen_xrefstm_offset_wrong() -> bytes:
    """7.5.8.4 Table 19: hybrid-xref.pdf whose trailer's XRefStm offset points 25 bytes past the
    start of the cross-reference stream (into its body)."""
    data = gen_hybrid_xref()
    at = data.index(b"/XRefStm ") + len(b"/XRefStm ")
    end = data.index(b" ", at)
    wrong = b"%d" % (int(data[at:end]) + 25)
    assert len(wrong) == end - at
    return data[:at] + wrong + data[end:]


def gen_startxref_last_damaged() -> bytes:
    """7.5.5, 7.5.6: incremental-update.pdf whose last startxref keyword is misspelled, so the only
    startxref left is the one of the original revision."""
    data = gen_incremental_update()
    at = data.rindex(b"startxref")
    return data[:at] + b"startxrf" + data[at + len(b"startxref"):]


def gen_inline_image() -> bytes:
    content = (b"q 100 0 0 100 72 600 cm BI /W 2 /H 2 /CS /G /BPC 8 ID \x00\xff\xff\x00 EI Q")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4)),
        (4, stream(b"", content)),
    ], binary=True)


def gen_page_tree_inherited() -> bytes:
    return simple_file([
        (1, catalog()),
        (2, pages(kids=[3], count=2)),
        (3, b"<< /Type /Pages /Parent 2 0 R /Kids [4 0 R 5 0 R] /Count 2 /MediaBox " + LETTER +
            b" /Resources << /Font << /F1 8 0 R >> >> >>"),
        (4, page(parent=3, mediabox=None, contents=6, resources=False)),
        (5, page(parent=3, mediabox=None, contents=7, resources=False)),
        (6, stream(b"", text_content(b"Page 1"))),
        (7, stream(b"", text_content(b"Page 2"))),
        (8, HELVETICA),
    ])


def gen_pdfa4e_3d() -> bytes:
    """A PDF 2.0 page with a 3D annotation (ISO 32000-2 13.6.2 Table 309, 13.6.3 Table 311), the content PDF/A-4e keeps (ISO 19005-4
    Annex B, issue #650). The 3D stream's Subtype is U3D (13.6.3; veraPDF PDF/A-4E rule 6.1.6.1-3) and its data a stand-in, not a
    U3D scene: nothing in Broadside reads it. The annotation is printed (F 4) and has a normal appearance, the poster a viewer shows
    when the 3D content is not active (13.6.2), as PDF/A requires (6.3.2, 6.3.3). The page draws a blue square in DeviceRGB."""
    poster = b"q 0.8 g 0 0 200 200 re f Q"
    id0 = file_id("pdfa4e-3d").hex().encode()
    return simple_file([
        (1, catalog(b" /Version /2.0")),
        (2, pages()),
        (3, page(contents=4, extra=b" /Annots [5 0 R]")),
        (4, stream(b"", b"0 0 1 rg 72 72 100 100 re f")),
        (5, b"<< /Type /Annot /Subtype /3D /Rect [72 500 272 700] /P 3 0 R /F 4 /Contents (A 3D model) "
            b"/3DD 6 0 R /3DA << /A /PO /D /PC >> /AP << /N 7 0 R >> >>"),
        (6, stream(b"/Type /3D /Subtype /U3D", b"U3D stand-in: not a scene")),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources << >>", poster)),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_measure_viewport() -> bytes:
    """A plan drawn at 1 in = 10 ft with a measured dimension line (12.9.1 Tables 265 to 268; 12.5.6.7 Table 178; issues #531, #667).
    The page's VP holds one viewport, BBox [36 36 576 756], named Plan, whose rectilinear measure (Subtype RL, R (1 in = 10 ft))
    converts x by C 0.1388889 (10/72) into ft, distances into ft (two decimal places) and areas into sq ft. The content strokes a
    288 x 216 room (40 ft by 30 ft) at [72 120 360 336] and labels it in Helvetica. Line annotation 6 runs along the room's top edge
    from (72 400) to (360 400): IT LineDimension, Cap true, Contents (40 ft), the same measure (object 5), and a normal appearance
    that draws the caption inline in a gap of the line, as Broadside's generator does."""
    content = (b"0 0 0 RG 1 w 72 120 288 216 re S"
               b" BT /F1 10 Tf 160 220 Td (ROOM 40 x 30 ft) Tj ET"
               b" BT /F1 8 Tf 72 60 Td (PLAN 1 in = 10 ft) Tj ET")
    appearance = (b"1 0 0 RG 1 w 72 400 m 205.25 400 l S 226.75 400 m 360 400 l S"
                  b" 1 0 0 rg BT /F1 9 Tf 207.243 396.769 Td (40 ft) Tj ET")
    measure = (b"<< /Type /Measure /Subtype /RL /R (1 in = 10 ft)"
               b" /X [<< /Type /NumberFormat /U (ft) /C 0.1388889 /D 100 >>]"
               b" /D [<< /Type /NumberFormat /U (ft) /C 1 /D 100 >>]"
               b" /A [<< /Type /NumberFormat /U (sq ft) /C 1 /D 100 >>] >>")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, font=8, extra=b" /Annots [6 0 R] /VP [<< /Type /Viewport /BBox [36 36 576 756] /Name (Plan) /Measure 5 0 R >>]")),
        (4, stream(b"", content)),
        (5, measure),
        (6, b"<< /Type /Annot /Subtype /Line /Rect [60 388 372 412] /P 3 0 R /F 4 /C [1 0 0] /L [72 400 360 400]"
            b" /IT /LineDimension /Cap true /Contents (40 ft) /Measure 5 0 R /AP << /N 7 0 R >> >>"),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [60 388 372 412] /Resources << /Font << /F1 8 0 R >> >>", appearance)),
        (8, HELVETICA),
    ])


def gen_annotations_link() -> bytes:
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(extra=b" /Annots [4 0 R]")),
        (4, b"<< /Type /Annot /Subtype /Link /Rect [72 700 300 724] /Border [0 0 0] "
            b"/QuadPoints [72 712 300 712 300 724 72 724 72 700 150 700 150 712 72 712] "
            b"/A << /S /URI /URI (https://example.com/) >> >>"),
    ])


def annotation(subtype: bytes, rect: bytes, extra: bytes = b"", ap: bool = True) -> bytes:
    """12.5.2 Table 166: an annotation dictionary on page 3 (/P) whose normal appearance is form 4."""
    body = b"<< /Type /Annot /Subtype /" + subtype + b" /Rect " + rect + b" /P 3 0 R"
    if ap:
        body += b" /AP << /N 4 0 R >>"
    return body + extra + b" >>"


def gen_annotations_subtypes() -> bytes:
    """12.5.6 Table 171: one annotation of each of the 28 standard subtypes on one page, plus one of the
    unknown subtype XBroadsideTest with every flag bit of Table 167 set; TrapNet is last (12.5.6.21). Every
    annotation that needs one (12.5.2: all but Popup, Link and a zero-size Projection) shares the normal
    appearance form 4. Relations: Text 10 <-> Popup 11 (Popup/Parent), reply 12 (IRT 10, RT R, State
    Accepted in the Review model); colours C/IC with 1, 3 and 4 components; Border array with a dash, BS
    and BE dictionaries; QuadPoints on Link, text markup and Redact; the Widget is a push button field
    listed in the catalog's AcroForm."""
    def rect(i: int) -> bytes:
        x, y = 40 + (i % 6) * 90, 700 - (i // 6) * 90
        return b"[%d %d %d %d]" % (x, y, x + 60, y + 40)

    objects: list[tuple[int, bytes]] = [
        (1, catalog(b" /AcroForm << /Fields [34 0 R] >>")),
        (2, pages()),
        (3, page(extra=b" /Annots [%s]" % b" ".join(b"%d 0 R" % n for n in [
            10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 30, 32, 33, 34, 35, 36,
            37, 39, 40, 41, 42, 43]))),
        (4, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10]", b"0 g 0 0 10 10 re f")),
        (10, annotation(b"Text", rect(0), b" /Contents (Note text) /NM (note-1) /M (D:20240102030405Z)"
                        b" /F 28 /C [1 1 0] /T (Alice) /Subj (Review) /CreationDate (D:20240101120000Z)"
                        b" /Popup 11 0 R /Name /Comment /Open true")),
        (11, annotation(b"Popup", b"[300 600 450 700]", b" /Parent 10 0 R /Open true", ap=False)),
        (12, annotation(b"Text", rect(2), b" /T (Bob) /IRT 10 0 R /RT /R /State (Accepted) /StateModel (Review)")),
        (13, annotation(b"Link", b"[220 700 280 740]", b" /Dest [3 0 R /Fit] /H /O"
                        b" /QuadPoints [222 702 278 702 278 738 222 738] /BS << /W 2 /S /U >>", ap=False)),
        (14, annotation(b"FreeText", rect(4), b" /DA (/Helv 12 Tf 0 g) /Q 1 /IT /FreeTextCallout"
                        b" /CL [10 10 50 50 60 50] /LE /OpenArrow /DS (font: 12pt Helvetica) /RC (<p>rich</p>)")),
        (15, annotation(b"Line", rect(5), b" /L [100 100 200 200] /LE [/Circle /ClosedArrow] /IC [1 0 0]"
                        b" /LL 10 /LLE 2 /LLO 1 /Cap true /CP /Top /CO [0 5] /IT /LineDimension")),
        (16, annotation(b"Square", rect(6), b" /BS << /Type /Border /W 2 /S /D /D [3 2] >> /IC [0 0 1]"
                        b" /BE << /S /C /I 1 >> /RD [1 2 3 4]")),
        (17, annotation(b"Circle", rect(7), b" /Border [0 0 2 [4 1]] /IC [0.5] /C [0 0 0 1]")),
        (18, annotation(b"Polygon", rect(8), b" /Vertices [10 10 50 10 30 40] /IT /PolygonCloud /BE << /S /C /I 2 >>")),
        (19, annotation(b"PolyLine", rect(9), b" /Path [[10 10] [50 10] [60 20 70 30 80 10]] /LE [/Square /Slash]")),
        (20, annotation(b"Highlight", rect(10), b" /QuadPoints [10 10 50 10 50 20 10 20]")),
        (21, annotation(b"Underline", rect(11), b" /QuadPoints [10 30 50 30 50 40 10 40]")),
        (22, annotation(b"Squiggly", rect(12), b" /QuadPoints [10 50 50 50 50 60 10 60]")),
        (23, annotation(b"StrikeOut", rect(13), b" /QuadPoints [10 70 50 70 50 80 10 80 60 70 90 70 90 80 60 80]")),
        (24, annotation(b"Caret", rect(14), b" /Sy /P /RD [1 1 1 1]")),
        (25, annotation(b"Stamp", rect(15), b" /IT /StampImage")),
        (26, annotation(b"Ink", rect(16), b" /InkList [[10 10 20 20 30 10] [40 40 50 50]]")),
        (27, annotation(b"FileAttachment", rect(17), b" /FS 28 0 R /Name /Paperclip /Contents (An attached file)"
                        b" /AF [28 0 R]")),
        (28, b"<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 29 0 R /UF 29 0 R >> >>"),
        (29, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain", b"attached")),
        (30, annotation(b"Sound", rect(18), b" /Sound 31 0 R /Name /Mic")),
        (31, stream(b"/Type /Sound /R 8000", b"\x00\x40\x80\xc0")),
        (32, annotation(b"Movie", rect(19), b" /T (Clip) /Movie << /F (movie.mp4) >> /A false")),
        (33, annotation(b"Screen", rect(20), b" /T (Screen) /MK << /R 90 /BC [1 0 0] /BG [1] /CA (Play) >>"
                        b" /A << /S /URI /URI (https://example.org/media) >>")),
        (34, annotation(b"Widget", rect(21), b" /FT /Btn /Ff 65536 /T (push) /H /P /MK << /CA (Push) /TP 0 >>")),
        (35, annotation(b"PrinterMark", rect(22), b" /F 68 /MN /ColorBar")),
        (36, annotation(b"Watermark", rect(23), b" /FixedPrint << /Type /FixedPrint /Matrix [1 0 0 1 72 -72] /H 0 /V 1 >>")),
        (37, annotation(b"3D", rect(24), b" /3DD 38 0 R /3DI false /3DB [0 0 60 40]")),
        (38, stream(b"/Type /3D /Subtype /U3D", b"U3D\x00")),
        (39, annotation(b"Redact", rect(25), b" /QuadPoints [10 10 50 10 50 20 10 20] /IC [1 0 0]"
                        b" /OverlayText (X) /Repeat true /DA (/Helv 10 Tf 0 g) /Q 2")),
        (40, annotation(b"Projection", b"[0 0 0 0]", ap=False)),
        (41, annotation(b"RichMedia", rect(27), b" /RichMediaContent << >> /RichMediaSettings << >>")),
        (42, annotation(b"XBroadsideTest", rect(28), b" /F 1023")),
        (43, annotation(b"TrapNet", b"[0 0 612 792]", b" /F 68 /LastModified (D:20240101000000Z) /AS /T1", ap=False)[:-3]
            + b" /AP << /N << /T1 4 0 R >> >> >>"),
    ]
    id0 = file_id("annotations-subtypes").hex().encode()
    return simple_file(objects, version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_annotations_appearance() -> bytes:
    """12.5.5 Algorithm "Appearance streams" and Table 170. Square 10: N stream with BBox [0 0 100 50] and
    Matrix [0 1 -1 0 0 0] on Rect [100 100 150 200] (AA = [0 1 -1 0 150 100]). Circle 11: Rect written
    unnormalized as [50 30 10 10] (7.9.5) with N BBox [0 0 20 20] (AA = [2 0 0 1 10 10]). Square 12: N is a
    state subdictionary (On, Off), D has only On, R is absent, AS /On. Every appearance stream has its own
    (empty) Resources, as 7.8.3 requires."""
    objects: list[tuple[int, bytes]] = [
        (1, catalog()),
        (2, pages()),
        (3, page(extra=b" /Annots [10 0 R 11 0 R 12 0 R]")),
        (4, stream(b"/Type /XObject /Subtype /Form /Resources << >> /BBox [0 0 100 50] /Matrix [0 1 -1 0 0 0]", b"1 0 0 rg 0 0 100 50 re f")),
        (5, stream(b"/Type /XObject /Subtype /Form /Resources << >> /BBox [0 0 20 20]", b"0 0 1 rg 0 0 20 20 re f")),
        (6, stream(b"/Type /XObject /Subtype /Form /Resources << >> /BBox [0 0 10 10]", b"0 1 0 rg 0 0 10 10 re f")),
        (7, stream(b"/Type /XObject /Subtype /Form /Resources << >> /BBox [0 0 10 10]", b"0.5 g 0 0 10 10 re f")),
        (8, stream(b"/Type /XObject /Subtype /Form /Resources << >> /BBox [0 0 10 10]", b"0 g 0 0 10 10 re f")),
        (10, b"<< /Type /Annot /Subtype /Square /Rect [100 100 150 200] /AP << /N 4 0 R >> >>"),
        (11, b"<< /Type /Annot /Subtype /Circle /Rect [50 30 10 10] /AP << /N 5 0 R >> >>"),
        (12, b"<< /Type /Annot /Subtype /Square /Rect [300 300 340 340] /AS /On"
             b" /AP << /N << /On 6 0 R /Off 7 0 R >> /D << /On 8 0 R >> >> >>"),
    ]
    return simple_file(objects)


def gen_annotations_nozoom() -> bytes:
    """12.5.3 Table 167 NoZoom and NoRotate, Figure 78, and 12.5.6.4 (a text annotation behaves as if both
    were set). Two 300 x 300 pages, the second with /Rotate 90, each with the same five annotations whose
    appearances are 40 x 40 squares with a black band along their top edge (so orientation shows): Square
    with F 12 (Print, NoZoom) red at [40 220 80 260]; F 20 (Print, NoRotate) blue at [180 220 220 260];
    F 28 (Print, NoZoom, NoRotate) green at [40 80 80 120]; F 4 grey at [180 80 220 120] for reference;
    and a Text annotation with F 4 (no NoZoom or NoRotate bit), yellow 20 x 20 at [120 150 140 170]. The
    page content strokes each rectangle in light grey, so the annotations' places at 100% stay visible."""
    def band(rgb: bytes, size: int) -> bytes:
        return stream(b"/Type /XObject /Subtype /Form /Resources << >> /BBox [0 0 %d %d]" % (size, size),
                      rgb + b" rg 0 0 %d %d re f 0 g 0 %d %d %d re f" % (size, size * 3 // 4, size * 3 // 4, size, size // 4))
    content = (b"0.75 G 1 w 40 220 40 40 re S 180 220 40 40 re S 40 80 40 40 re S 180 80 40 40 re S"
               b" 120 150 20 20 re S")
    box = b"[0 0 300 300]"

    def annotations(first: int, parent: int) -> list[tuple[int, bytes]]:
        return [
            (first, b"<< /Type /Annot /Subtype /Square /Rect [40 220 80 260] /F 12 /P %d 0 R /AP << /N 6 0 R >> >>" % parent),
            (first + 1, b"<< /Type /Annot /Subtype /Square /Rect [180 220 220 260] /F 20 /P %d 0 R /AP << /N 7 0 R >> >>" % parent),
            (first + 2, b"<< /Type /Annot /Subtype /Square /Rect [40 80 80 120] /F 28 /P %d 0 R /AP << /N 8 0 R >> >>" % parent),
            (first + 3, b"<< /Type /Annot /Subtype /Square /Rect [180 80 220 120] /F 4 /P %d 0 R /AP << /N 9 0 R >> >>" % parent),
            (first + 4, b"<< /Type /Annot /Subtype /Text /Rect [120 150 140 170] /F 4 /P %d 0 R /AP << /N 15 0 R >> >>" % parent),
        ]

    objects: list[tuple[int, bytes]] = [
        (1, catalog()),
        (2, pages([3, 4])),
        (3, page(mediabox=box, contents=5, extra=b" /Annots [10 0 R 11 0 R 12 0 R 13 0 R 14 0 R]")),
        (4, page(mediabox=box, contents=5, extra=b" /Rotate 90 /Annots [20 0 R 21 0 R 22 0 R 23 0 R 24 0 R]")),
        (5, stream(b"", content)),
        (6, band(b"1 0 0", 40)),
        (7, band(b"0 0 1", 40)),
        (8, band(b"0 0.6 0", 40)),
        (9, band(b"0.5 0.5 0.5", 40)),
        (15, band(b"1 0.8 0", 20)),
    ]
    objects += annotations(10, 3)
    objects += annotations(20, 4)
    objects.sort(key=lambda item: item[0])
    return simple_file(objects)


def gen_annotations_malformed() -> bytes:
    """12.5 real-world deviations, two pages. Page 3's Annots: [null 9 0 R (an integer) 10 10 11 12 13 14 15
    16 << direct >>]: 10 is listed twice; 11 has no Subtype; 12 has a three-number Rect; 13 is a Highlight
    with 7 QuadPoints numbers; 14 has an N state subdictionary but no AS; 15's N stream has no BBox; 16's P
    names page 4, whose Annots lists 16 too. Page 4 also holds 17: a Line with RT but no IRT, Popup -> 18
    (a Popup whose Parent is 19), State without StateModel, F 2048, C with two components, Border [1],
    and a Link 19 with both A and Dest. PDF 1.7, so a missing appearance is not a deviation."""
    objects: list[tuple[int, bytes]] = [
        (1, catalog()),
        (2, pages([3, 4])),
        (3, page(extra=b" /Annots [null 9 0 R 10 0 R 10 0 R 11 0 R 12 0 R 13 0 R 14 0 R 15 0 R 16 0 R"
                       b" << /Type /Annot /Subtype /Square /Rect [0 0 10 10] >>]")),
        (4, page(extra=b" /Annots [16 0 R 17 0 R 18 0 R 19 0 R]")),
        (5, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10]", b"0 g 0 0 10 10 re f")),
        (6, stream(b"/Type /XObject /Subtype /Form", b"0 g 0 0 10 10 re f")),
        (9, b"42"),
        (10, b"<< /Type /Annot /Subtype /Square /Rect [10 10 20 20] /P 3 0 R >>"),
        (11, b"<< /Type /Annot /Rect [30 10 40 20] /P 3 0 R >>"),
        (12, b"<< /Type /Annot /Subtype /Circle /Rect [1 2 3] /P 3 0 R >>"),
        (13, b"<< /Type /Annot /Subtype /Highlight /Rect [50 10 60 20] /P 3 0 R /QuadPoints [1 2 3 4 5 6 7] >>"),
        (14, b"<< /Type /Annot /Subtype /Square /Rect [70 10 80 20] /P 3 0 R /AP << /N << /On 5 0 R >> >> >>"),
        (15, b"<< /Type /Annot /Subtype /Square /Rect [90 10 100 20] /P 3 0 R /AP << /N 6 0 R >> >>"),
        (16, b"<< /Type /Annot /Subtype /Square /Rect [110 10 120 20] /P 4 0 R >>"),
        (17, b"<< /Type /Annot /Subtype /Text /Rect [10 50 20 60] /P 4 0 R /RT /Group /Popup 18 0 R"
             b" /State (Accepted) /F 2048 /C [1 0] /Border [1] >>"),
        (18, b"<< /Type /Annot /Subtype /Popup /Rect [30 50 90 90] /P 4 0 R /Parent 19 0 R >>"),
        (19, b"<< /Type /Annot /Subtype /Link /Rect [10 100 50 120] /P 4 0 R /Dest [4 0 R /Fit]"
             b" /A << /S /URI /URI (https://example.com/) >> >>"),
    ]
    return simple_file(objects)


def gen_outline() -> bytes:
    return simple_file([
        (1, catalog(b" /Outlines 4 0 R /PageMode /UseOutlines")),
        (2, pages()),
        (3, page()),
        (4, b"<< /Type /Outlines /First 5 0 R /Last 6 0 R /Count 2 >>"),
        (5, b"<< /Title (First) /Parent 4 0 R /Next 6 0 R /Dest [3 0 R /Fit] >>"),
        (6, b"<< /Title (Second) /Parent 4 0 R /Prev 5 0 R /Dest [3 0 R /XYZ 0 792 0] >>"),
    ])


def gen_name_tree_dests() -> bytes:
    return simple_file([
        (1, catalog(b" /Names << /Dests 4 0 R >>")),
        (2, pages()),
        (3, page()),
        (4, b"<< /Kids [5 0 R 6 0 R] >>"),
        (5, b"<< /Limits [(alpha) (beta)] /Names [(alpha) [3 0 R /Fit] (beta) [3 0 R /XYZ 0 792 0]] >>"),
        (6, b"<< /Limits [(gamma) (gamma)] /Names [(gamma) [3 0 R /FitH 792]] >>"),
    ])


def tree_key(key: bytes) -> bytes:
    """A name-tree key as a PDF string: literal when printable ASCII, hexadecimal otherwise (7.3.4)."""
    if all(0x20 <= b < 0x7F and b not in b"()\\" for b in key):
        return b"(" + key + b")"
    return b"<" + key.hex().upper().encode() + b">"


def build_tree(objects: list[tuple[int, bytes]], first_num: int, entries: list[tuple[bytes, bytes]],
               fanouts: list[int], entries_key: bytes, key_bytes) -> int:
    """7.9.6/7.9.7: lays sorted (key, value) pairs out as a balanced tree of indirect nodes, appended to
    ``objects`` from ``first_num``. ``fanouts[0]`` pairs per leaf, then kids per node for each level up;
    the root is written last, has only Kids and no Limits. Returns the root's object number."""
    num = first_num
    level = []  # (num, least key, greatest key)
    for i in range(0, len(entries), fanouts[0]):
        chunk = entries[i:i + fanouts[0]]
        pairs = b" ".join(key_bytes(k) + b" " + v for k, v in chunk)
        objects.append((num, b"<< /Limits [%s %s] /%s [%s] >>" % (
            key_bytes(chunk[0][0]), key_bytes(chunk[-1][0]), entries_key, pairs)))
        level.append((num, chunk[0][0], chunk[-1][0]))
        num += 1
    for fanout in fanouts[1:]:
        upper = []
        for i in range(0, len(level), fanout):
            chunk = level[i:i + fanout]
            kids = b" ".join(b"%d 0 R" % n for n, _, _ in chunk)
            objects.append((num, b"<< /Limits [%s %s] /Kids [%s] >>" % (
                key_bytes(chunk[0][1]), key_bytes(chunk[-1][2]), kids)))
            upper.append((num, chunk[0][1], chunk[-1][2]))
            num += 1
        level = upper
    objects.append((num, b"<< /Kids [%s] >>" % b" ".join(b"%d 0 R" % n for n, _, _ in level)))
    return num


def gen_name_tree_deep() -> bytes:
    """7.9.6, Table 36; 12.3.2.4: a Dests name tree four levels deep (root, two intermediate levels,
    leaves) holding 200 keys, sorted byte by byte: a key that is a prefix of another ((a) before (ab)),
    PDFDocEncoding keys whose byte order differs from their text order (<18> breve sorts before (A);
    <80> bullet before <E9> e-acute), and UTF-16BE keys with the BOM (<FEFF0061> also reads as "a").
    Each value is [3 0 R /XYZ 0 i null] where i is the key's position in byte order."""
    keys = [b"a", b"ab", b"\x18", b"\x80", b"\xe9", b"\xfe\xff\x00a", b"\xfe\xff\x00\xe9"]
    keys += [b"n%03d" % i for i in range(1, 194)]
    keys.sort()
    entries = [(k, b"[3 0 R /XYZ 0 %d null]" % i) for i, k in enumerate(keys)]
    objects = [(2, pages()), (3, page())]
    root = build_tree(objects, 4, entries, [10, 4, 3], b"Names", tree_key)
    return simple_file([(1, catalog(b" /Names << /Dests %d 0 R >>" % root))] + objects)


def gen_number_tree_deep() -> bytes:
    """7.9.7, Table 37; 12.4.2: twelve pages whose /PageLabels number tree has three levels (root,
    intermediate nodes, leaves) and nine keys, so a page between two keys takes the nearest lower key."""
    labels = [(0, b"<< /S /r >>"), (1, b"<< /S /D >>"), (2, b"<< /S /D /St 10 >>"), (4, b"<< /P (A-) >>"),
              (5, b"<< /S /A >>"), (7, b"<< /S /a /P (x) >>"), (8, b"<< /S /R /St 4 >>"),
              (10, b"<< /S /D /P (B-) /St 1 >>"), (11, b"<< /S /D >>")]
    objects: list[tuple[int, bytes]] = []
    root = build_tree(objects, 3, [(str(k).encode(), v) for k, v in labels], [3, 2], b"Nums",
                      lambda k: k)
    first_page = root + 1
    page_nums = list(range(first_page, first_page + 12))
    return simple_file([(1, catalog(b" /PageLabels %d 0 R" % root)), (2, pages(page_nums))]
                       + objects + [(n, page()) for n in page_nums])


def gen_name_tree_broken() -> bytes:
    """7.9.6, Table 36, broken six ways: leaf 7's Limits [(a) (c)] do not hold its key (d); leaf 8's
    keys are not sorted ((f) before (e)); intermediate node 6 has no Limits; key (g) is in leaf 8 and
    again in leaf 9; node 6's Kids list the root 4 (a cycle); leaf 9's Names array has an odd length
    (a dangling key (i)). Every key still resolves."""
    def dest(top: int) -> bytes:
        return b"[3 0 R /XYZ 0 %d null]" % top
    return simple_file([
        (1, catalog(b" /Names << /Dests 4 0 R >>")),
        (2, pages()),
        (3, page()),
        (4, b"<< /Kids [5 0 R 6 0 R] >>"),
        (5, b"<< /Limits [(a) (g)] /Kids [7 0 R 8 0 R] >>"),
        (6, b"<< /Kids [9 0 R 4 0 R] >>"),
        (7, b"<< /Limits [(a) (c)] /Names [(a) %s (b) %s (d) %s] >>" % (dest(1), dest(2), dest(4))),
        (8, b"<< /Limits [(e) (g)] /Names [(f) %s (e) %s (g) %s] >>" % (dest(6), dest(5), dest(7))),
        (9, b"<< /Limits [(g) (i)] /Names [(g) %s (h) %s (i)] >>" % (dest(70), dest(8))),
    ])


def gen_destinations_all() -> bytes:
    """12.3.2.2 Table 149 and 12.3.2.4: a Dests name tree with one entry per explicit form (XYZ with
    numbers, with nulls and with zoom 0; Fit; FitH with a number and with null; FitV; FitR; FitB;
    FitBH; FitBV), a value in the dictionary form << /D [...] >> with an extra attribute, and a value
    that is an indirect array; the PDF 1.1 catalog /Dests dictionary keyed by name (/Chap6); and an
    outline whose items refer to a destination by name (/Dest /Chap6) and by string (/Dest (alpha))."""
    names = [
        (b"alpha", b"[3 0 R /XYZ 0 792 null]"),
        (b"fit", b"[3 0 R /Fit]"),
        (b"fitb", b"[3 0 R /FitB]"),
        (b"fitbh", b"[3 0 R /FitBH 700]"),
        (b"fitbv", b"[3 0 R /FitBV 36]"),
        (b"fith", b"[3 0 R /FitH 650]"),
        (b"fith-null", b"[3 0 R /FitH null]"),
        (b"fitr", b"[3 0 R /FitR 10 20 300 400.5]"),
        (b"fitv", b"[3 0 R /FitV 50]"),
        (b"indirect", b"9 0 R"),
        (b"with-d", b"<< /D [3 0 R /Fit] /Note (an additional attribute) >>"),
        (b"xyz", b"[3 0 R /XYZ 72 720 1.5]"),
        (b"xyz-null", b"[3 0 R /XYZ null null null]"),
        (b"xyz-zero", b"[3 0 R /XYZ 10 20 0]"),
    ]
    assert [k for k, _ in names] == sorted(k for k, _ in names)
    pairs = b" ".join(b"(" + k + b") " + v for k, v in names)
    return simple_file([
        (1, catalog(b" /Names << /Dests 4 0 R >> /Dests 5 0 R /Outlines 6 0 R")),
        (2, pages()),
        (3, page()),
        (4, b"<< /Names [" + pairs + b"] >>"),
        (5, b"<< /Chap6 [3 0 R /FitV 72] >>"),
        (6, b"<< /Type /Outlines /First 7 0 R /Last 8 0 R /Count 2 >>"),
        (7, b"<< /Title (Chapter 6) /Parent 6 0 R /Next 8 0 R /Dest /Chap6 >>"),
        (8, b"<< /Title (Alpha) /Parent 6 0 R /Prev 7 0 R /Dest (alpha) >>"),
        (9, b"[3 0 R /FitH 500]"),
    ])


def gen_outline_full() -> bytes:
    """12.3.3 Tables 150-152: an outline three levels deep. Part I (open, Count 2) holds Chapter 1
    (closed, Count -1, holding Section 1.1) and Chapter 2 (a URI action); Part II (closed, Count -2)
    holds Chapter 3 (UTF-16BE title, red /C [1 0 0], bold italic /F 3, a GoTo action to the named
    destination (alpha)) and Chapter 4 (an /SE structure element and an explicit destination).
    The outline's Count is 4: the two parts and Part I's two children."""
    utf16_title = b"<FEFF" + "Chapter 3 – Übersicht".encode("utf-16-be").hex().upper().encode() + b">"
    return simple_file([
        (1, catalog(b" /Outlines 4 0 R /PageMode /UseOutlines /StructTreeRoot 12 0 R"
                    b" /Names << /Dests << /Names [(alpha) [3 0 R /XYZ 0 792 null]] >> >>")),
        (2, pages()),
        (3, page()),
        (4, b"<< /Type /Outlines /First 5 0 R /Last 9 0 R /Count 4 >>"),
        (5, b"<< /Title (Part I) /Parent 4 0 R /Next 9 0 R /First 6 0 R /Last 8 0 R /Count 2"
            b" /Dest [3 0 R /Fit] >>"),
        (6, b"<< /Title (Chapter 1) /Parent 5 0 R /Next 8 0 R /First 7 0 R /Last 7 0 R /Count -1"
            b" /Dest [3 0 R /FitH 700] >>"),
        (7, b"<< /Title (Section 1.1) /Parent 6 0 R /Dest [3 0 R /XYZ 72 700 null] >>"),
        (8, b"<< /Title (Chapter 2) /Parent 5 0 R /Prev 6 0 R"
            b" /A << /S /URI /URI (https://example.org/chapter-2) >> >>"),
        (9, b"<< /Title (Part II) /Parent 4 0 R /Prev 5 0 R /First 10 0 R /Last 11 0 R /Count -2 >>"),
        (10, b"<< /Title " + utf16_title + b" /Parent 9 0 R /Next 11 0 R /C [1 0 0] /F 3"
             b" /A << /S /GoTo /D (alpha) >> >>"),
        (11, b"<< /Title (Chapter 4) /Parent 9 0 R /Prev 10 0 R /SE 13 0 R /Dest [3 0 R /FitB] >>"),
        (12, b"<< /Type /StructTreeRoot /K 13 0 R >>"),
        (13, b"<< /Type /StructElem /S /H1 /P 12 0 R >>"),
    ])


def gen_outline_broken() -> bytes:
    """12.3.3 Tables 150-151, broken: item 5 has both /Dest and /A; item 6 has no /Title; item 7's
    /Next points back at item 6 (a cycle in the sibling chain); item 8's /First points at its
    ancestor 5; the outline's /Last names item 6, not 7 where the chain ends; item 7 has a child
    but Count 0 (neither open nor closed); the outline's Count is negative."""
    return simple_file([
        (1, catalog(b" /Outlines 4 0 R")),
        (2, pages()),
        (3, page()),
        (4, b"<< /Type /Outlines /First 5 0 R /Last 6 0 R /Count -5 >>"),
        (5, b"<< /Title (One) /Parent 4 0 R /Next 6 0 R /First 8 0 R /Last 8 0 R /Count 1"
            b" /Dest [3 0 R /Fit] /A << /S /URI /URI (https://example.org/) >> >>"),
        (6, b"<< /Parent 4 0 R /Prev 5 0 R /Next 7 0 R /Dest [3 0 R /Fit] >>"),
        (7, b"<< /Title (Three) /Parent 4 0 R /Prev 6 0 R /Next 6 0 R /First 9 0 R /Last 9 0 R"
            b" /Count 0 >>"),
        (8, b"<< /Title (One.One) /Parent 5 0 R /First 5 0 R /Last 5 0 R >>"),
        (9, b"<< /Title (Three.One) /Parent 7 0 R >>"),
    ])


def link(action: bytes) -> bytes:
    """12.5.6.5 Table 176: a link annotation with no border whose A entry is ``action``."""
    return b"<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Border [0 0 0] /A " + action + b" >>"


def gen_actions_all() -> bytes:
    """12.6 Actions: every action type of Table 201, each in the A entry of its own link annotation
    (objects 40-59, in table order: GoTo with D and SD, GoToR with a string F and a page number, GoToE
    with a nested target dictionary three levels deep (Table 205), GoToDp, Launch with a file
    specification dictionary and the deprecated Win dictionary (Table 208), Thread with an index
    into the catalog's Threads and a bead index, URI relative to the catalog's URI Base (Table 211)
    with IsMap, Sound, Movie naming a movie annotation, Hide with an annotation and a field name,
    Named NextPage with a non-standard /Print next, SubmitForm (12.7.6.2: URL file specification,
    Fields mixing a reference and a name, Flags 13, CharSet), ResetForm (Flags 1), ImportData,
    SetOCGState with PreserveRB false, Rendition with OP 0 and JS, Trans, GoTo3DView with the
    name /F, JavaScript in a stream, RichMediaExecute with a command and two arguments). The GoTo
    action's Next is an array of two actions, the first of which has a Next of its own.
    Trigger events (12.6.3): the catalog's OpenAction (a go-to action) and AA (Table 200: WC WS DS WP
    DP), the page's AA (Table 198: O C), a link annotation's AA (Table 197: E X D U PO PC PV PI) and
    a widget merged with its text field (object 69) whose AA has Table 199's K F V C and Table 197's
    Fo Bl. The name dictionary's JavaScript tree has one document-level script (7.7.4)."""
    id0 = file_id("actions-all").hex().encode()

    def js(text: bytes) -> bytes:
        return b"<< /S /JavaScript /JS (" + text + b") >>"

    catalog_aa = b" ".join(b"/%s %s" % (k, js(k + b"\\(\\);")) for k in [b"WC", b"WS", b"DS", b"WP", b"DP"])
    annot_aa = b" ".join(b"/%s %s" % (k, js(k + b"\\(\\);")) for k in [b"E", b"X", b"D", b"U", b"PO", b"PC", b"PV", b"PI"])
    field_aa = b" ".join(b"/%s %s" % (k, js(k + b"\\(\\);")) for k in [b"K", b"F", b"V", b"C", b"Fo", b"Bl"])
    appearance = b" /AP << /N 81 0 R >>"
    annots = list(range(40, 60)) + [60, 68, 69, 72, 74, 77]
    return simple_file([
        (1, catalog(b" /OpenAction << /S /GoTo /D [3 0 R /Fit] >>"
                    b" /AA << " + catalog_aa + b" >>"
                    b" /URI << /Base (https://example.com/) >>"
                    b" /Names << /JavaScript << /Names [(init) 79 0 R] >> >>"
                    b" /Threads [65 0 R] /OCProperties << /OCGs [70 0 R 71 0 R] /D << /Order [70 0 R 71 0 R] >> >>"
                    b" /AcroForm << /Fields [69 0 R] /CO [69 0 R] >> /StructTreeRoot 61 0 R /DPartRoot 63 0 R")),
        (2, pages()),
        (3, page(extra=b" /AA << /O << /S /Named /N /FirstPage >> /C " + js(b"pageClosed\\(\\);") + b" >>"
                       b" /B [66 0 R] /Annots [" + b" ".join(b"%d 0 R" % n for n in annots) + b"]")),
        (40, link(b"<< /Type /Action /S /GoTo /D [3 0 R /XYZ 0 792 null] /SD [62 0 R /Fit]"
                  b" /Next [<< /S /Named /N /LastPage /Next " + js(b"nested\\(\\);") + b" >>"
                  b" << /S /URI /URI (https://example.com/next) >>] >>")),
        (41, link(b"<< /S /GoToR /F (other.pdf) /D [0 /Fit] /NewWindow true >>")),
        (42, link(b"<< /S /GoToE /D (Chapter 1) /NewWindow false"
                  b" /T << /R /P /T << /R /C /N (embedded.pdf) /T << /R /C /P 0 /A (attached) >> >> >> >>")),
        (43, link(b"<< /S /GoToDp /Dp 82 0 R >>")),
        (44, link(b"<< /S /Launch /F << /Type /Filespec /F (readme.txt) /UF (readme.txt) >>"
                  b" /Win << /F (notepad.exe) /D (C:\\\\Temp) /O (print) /P (readme.txt) >> /NewWindow true >>")),
        (45, link(b"<< /S /Thread /D 0 /B 0 >>")),
        (46, link(b"<< /S /URI /URI (docs/index.html) /IsMap true >>")),
        (47, link(b"<< /S /Sound /Sound 67 0 R /Volume 0.25 /Synchronous true /Repeat false /Mix true >>")),
        (48, link(b"<< /S /Movie /Annotation 68 0 R /Operation /Pause >>")),
        (49, link(b"<< /S /Hide /T [40 0 R (email)] /H false >>")),
        (50, link(b"<< /S /Named /N /NextPage /Next << /S /Named /N /Print >> >>")),
        (51, link(b"<< /S /SubmitForm /F << /FS /URL /F (https://example.com/submit) >>"
                  b" /Fields [69 0 R (name.first)] /Flags 13 /CharSet (utf-8) >>")),
        (52, link(b"<< /S /ResetForm /Fields [(email)] /Flags 1 >>")),
        (53, link(b"<< /S /ImportData /F (data.fdf) >>")),
        (54, link(b"<< /S /SetOCGState /State [/OFF 70 0 R /Toggle 71 0 R 70 0 R] /PreserveRB false >>")),
        (55, link(b"<< /S /Rendition /OP 0 /AN 72 0 R /R 73 0 R /JS (play\\(\\);) >>")),
        (56, link(b"<< /S /Trans /Trans << /Type /Trans /S /Dissolve /D 0.5 >> >>")),
        (57, link(b"<< /S /GoTo3DView /TA 74 0 R /V /F >>")),
        (58, link(b"<< /S /JavaScript /JS 76 0 R >>")),
        (59, link(b"<< /S /RichMediaExecute /TA 77 0 R /TI 78 0 R"
                  b" /CMD << /Type /RichMediaCommand /C (play) /A [(intro) 2 true] >> >>")),
        (60, b"<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Border [0 0 0] /AA << " + annot_aa + b" >> >>"),
        (61, b"<< /Type /StructTreeRoot /K 62 0 R >>"),
        (62, b"<< /Type /StructElem /S /P /P 61 0 R /Pg 3 0 R >>"),
        (63, b"<< /Type /DPartRoot /DPartRootNode 64 0 R >>"),
        (64, b"<< /Type /DPart /Parent 63 0 R /DParts [[82 0 R]] >>"),
        (65, b"<< /Type /Thread /F 66 0 R /I << /Title (Article) >> >>"),
        (66, b"<< /Type /Bead /T 65 0 R /N 66 0 R /V 66 0 R /P 3 0 R /R [0 0 100 100] >>"),
        (67, stream(b"/Type /Sound /R 8000 /C 1 /B 8 /E /Raw", b"\x80\xa0\x80\x60")),
        (68, b"<< /Type /Annot /Subtype /Movie /Rect [0 0 10 10] /T (Clip) /Movie << /F (clip.mov) >>" + appearance + b" >>"),
        (69, b"<< /Type /Annot /Subtype /Widget /Rect [0 0 10 10] /P 3 0 R /FT /Tx /T (email)"
             b" /AA << " + field_aa + b" >>" + appearance + b" >>"),
        (70, b"<< /Type /OCG /Name (One) >>"),
        (71, b"<< /Type /OCG /Name (Two) >>"),
        (72, b"<< /Type /Annot /Subtype /Screen /Rect [0 0 10 10] /P 3 0 R" + appearance + b" >>"),
        (73, b"<< /Type /Rendition /S /MR /C << /Type /MediaClip /S /MCD /D << /Type /Filespec /F (clip.mp4) >> /CT (video/mp4) >> >>"),
        (74, b"<< /Type /Annot /Subtype /3D /Rect [0 0 10 10] /3DD 75 0 R" + appearance + b" >>"),
        (75, stream(b"/Type /3D /Subtype /U3D", b"")),
        (76, stream(b"", b'app.alert("stream");')),
        (77, b"<< /Type /Annot /Subtype /RichMedia /Rect [0 0 10 10] /RichMediaContent << /Configurations [] >>"
             + appearance + b" >>"),
        (78, b"<< /Type /RichMediaInstance /Subtype /Video >>"),
        (79, js(b"var initialised = true;")),
        (82, b"<< /Type /DPart /Parent 64 0 R /Start 3 0 R >>"),
        (81, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10]", b"")),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_actions_preserved() -> bytes:
    """12.6 Actions that the library keeps as data and never performs (JavaScript 12.6.4.17, Sound
    12.6.4.9, Movie 12.6.4.10, Rendition 12.6.4.14, Rich-Media-Execute 12.6.4.18), each an indirect
    object written in bytes a re-serializer would change, so that a save proves they are copied
    byte for byte: object 10, a script in a literal string with escapes (\\( \\" \\053 \\r \\n, 7.3.4.2
    Table 3) and a backslash-EOL continuation; 11, a script in a hexadecimal string; 12, a script in a
    Flate stream (object 27; the catalog's OpenAction); 13, a script action whose type is written /Java#53cript
    (7.3.5: the same name as /JavaScript); 14, a sound action with /Volume .50 and a four-sample raw
    sound (13.3, object 15); 16, a rendition action with a rendition dictionary and a script stream
    (object 17); 18, a movie action naming the movie annotation 19; 20, a rich-media-execute action
    with TA, TI and CMD; 23 and 24, two go-to actions whose Next entries name each other (a cycle).
    Objects 30-37 are the link annotations holding them; object 13 is the name dictionary's
    document-level script (7.7.4) and object 11 the page's open action (Table 198)."""
    sound = bytes([0x80, 0xA0, 0x80, 0x60])
    script = b"app.alert('flate');"
    links = list(range(30, 38))
    return simple_file([
        (1, catalog(b" /OpenAction 12 0 R /Names << /JavaScript << /Names [(doc) 13 0 R] >> >>")),
        (2, pages()),
        (3, page(extra=b" /AA << /O 11 0 R >> /Annots [" + b" ".join(b"%d 0 R" % n for n in links + [19, 21]) + b"]")),
        (10, b"<<  /S/JavaScript /JS (app.alert\\(\\\"hi\\\"\\);\\053\\r\\n// one \\\nline) >>"),
        (11, b"<</S /JavaScript/JS <6170702E616C6572742827686578272920>>>"),
        (12, b"<< /S /JavaScript /JS 27 0 R >>"),
        (13, b"<< /Type /Action /S /Java#53cript /JS (var x = 1;) >>"),
        (14, b"<< /S /Sound /Sound 15 0 R /Volume .50 /Mix true >>"),
        (15, stream(b"/Type /Sound /R 8000 /C 1 /B 8 /E /Raw", sound)),
        (16, b"<< /S /Rendition /OP 4 /AN 21 0 R /R << /Type /Rendition /S /MR"
             b" /C << /Type /MediaClip /S /MCD /D << /Type /Filespec /F (clip.mp4) >> /CT (video/mp4) >> >> /JS 17 0 R >>"),
        (17, stream(b"", b"play();")),
        (18, b"<< /S /Movie /Annotation 19 0 R /Operation /Play /Rate 2.0 >>"),
        (19, b"<< /Type /Annot /Subtype /Movie /Rect [0 0 10 10] /Movie << /F (clip.mov) >> /AP << /N 25 0 R >> >>"),
        (20, b"<< /S /RichMediaExecute /TA 22 0 R /TI 26 0 R /CMD << /C (rewind) /A 0.0 >> >>"),
        (21, b"<< /Type /Annot /Subtype /Screen /Rect [0 0 10 10] /P 3 0 R /AP << /N 25 0 R >> >>"),
        (22, b"<< /Type /Annot /Subtype /RichMedia /Rect [0 0 10 10] /RichMediaContent << >> /AP << /N 25 0 R >> >>"),
        (23, b"<< /S /GoTo /D [3 0 R /Fit] /Next 24 0 R >>"),
        (24, b"<< /S /GoTo /D [3 0 R /FitH 700] /Next [23 0 R] >>"),
        (25, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10]", b"")),
        (26, b"<< /Type /RichMediaInstance /Subtype /Video >>"),
        (27, stream(b"/Filter /FlateDecode", flate(script))),
        (30, link(b"10 0 R")),
        (31, link(b"11 0 R")),
        (32, link(b"13 0 R")),
        (33, link(b"14 0 R")),
        (34, link(b"16 0 R")),
        (35, link(b"18 0 R")),
        (36, link(b"20 0 R")),
        (37, link(b"23 0 R")),
    ])


XMP = (b'<?xpacket begin="\xef\xbb\xbf" id="W5M0MpCehiHzreSzNTczkc9d"?>\n'
       b'<x:xmpmeta xmlns:x="adobe:ns:meta/">\n'
       b' <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">\n'
       b'  <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">\n'
       b'   <dc:title><rdf:Alt><rdf:li xml:lang="x-default">Broadside</rdf:li></rdf:Alt></dc:title>\n'
       b'  </rdf:Description>\n'
       b' </rdf:RDF>\n'
       b'</x:xmpmeta>\n'
       b'<?xpacket end="w"?>')


def gen_acroform_fields() -> bytes:
    """12.7 interactive forms: one field of each type, PDF 2.0, two pages. AcroForm 4 (12.7.3 Table 224):
    Fields, CO, DA, DR (Helv 5, ZaDb 6), Q, SigFlags 1. Fields (12.7.4, Tables 226-228): 10 `name` text
    field merged with its widget (TU, TM, V, DV, MaxLen, DA, AA with a C trigger 26); 11 `person`
    non-terminal carrying FT Tx, DA, Q 1 and Ff 2 (Required) for its merged kids 12 `first` (inherits all)
    and 13 `last` (own Ff 1: ReadOnly only, UTF-16 V); 14 `agree` check box (12.7.5.2.3) with widgets 15
    (page 3) and 25 (page 30), on state Yes; 16 `color` radio group (12.7.5.2.4, Ff Radio + NoToggleToOff,
    Opt with a duplicate export value, index-named states /0 /1 /2, V /1); 20 `submit` push button whose A
    is a reset-form action naming `person` and field 14; 21 `country` combo box (Combo + Edit, export/display
    pairs, V the export value, DA from the AcroForm); 22 `toppings` multi-select list box (V array, I, TI);
    23 `sig` invisible signature field (12.7.5.5, zero Rect) with Lock 27 and SV 28 (Tables 235-237)."""
    text = b" /AP << /N 7 0 R >>"

    def states(state: bytes) -> bytes:
        return b" /AP << /N << /%s 8 0 R /Off 9 0 R >> /D << /%s 8 0 R /Off 9 0 R >> >>" % (state, state)

    def widget(rect: bytes, page_num: int = 3) -> bytes:
        return b"<< /Type /Annot /Subtype /Widget /Rect " + rect + b" /P %d 0 R /F 4" % page_num

    objects: list[tuple[int, bytes]] = [
        (1, catalog(b" /AcroForm 4 0 R")),
        (2, pages([3, 30])),
        (3, page(extra=b" /Annots [10 0 R 12 0 R 13 0 R 15 0 R 17 0 R 18 0 R 19 0 R 20 0 R 21 0 R 22 0 R 23 0 R]")),
        (4, b"<< /Fields [10 0 R 11 0 R 14 0 R 16 0 R 20 0 R 21 0 R 22 0 R 23 0 R] /CO [10 0 R]"
            b" /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R /ZaDb 6 0 R >> >> /Q 0 /SigFlags 1 >>"),
        (5, HELVETICA),
        (6, b"<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>"),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 200 20] /Resources << /Font << /Helv 5 0 R >> >>",
                   b"/Tx BMC BT /Helv 12 Tf 2 5 Td (Ada) Tj ET EMC")),
        (8, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Resources << /Font << /ZaDb 6 0 R >> >>",
                   b"q BT /ZaDb 12 Tf 4 5 Td (4) Tj ET Q")),
        (9, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 20 20]", b"0 g 0 0 20 20 re S")),
        (10, widget(b"[50 700 250 720]") + text + b" /FT /Tx /T (name) /TU (Your name) /TM (full_name)"
             b" /V (Ada) /DV (Anonymous) /MaxLen 40 /DA (/Helv 12 Tf 0 g) /AA << /C 26 0 R >> >>"),
        (11, b"<< /T (person) /FT /Tx /DA (/Helv 10 Tf 0 0 1 rg) /Q 1 /Ff 2 /Kids [12 0 R 13 0 R] >>"),
        (12, widget(b"[50 670 150 690]") + text + b" /Parent 11 0 R /T (first) /V (Grace) >>"),
        (13, widget(b"[160 670 260 690]") + text + b" /Parent 11 0 R /T (last) /Ff 1 /V <FEFF004C00F60076> >>"),
        (14, b"<< /FT /Btn /T (agree) /V /Yes /DV /Off /Kids [15 0 R 25 0 R] >>"),
        (15, widget(b"[50 640 70 660]") + states(b"Yes") + b" /Parent 14 0 R /AS /Yes /MK << /CA (4) >> >>"),
        (16, b"<< /FT /Btn /Ff 49152 /T (color) /V /1 /Opt [(Red) (Green) (Green)] /Kids [17 0 R 18 0 R 19 0 R] >>"),
        (17, widget(b"[50 610 70 630]") + states(b"0") + b" /Parent 16 0 R /AS /Off >>"),
        (18, widget(b"[80 610 100 630]") + states(b"1") + b" /Parent 16 0 R /AS /1 >>"),
        (19, widget(b"[110 610 130 630]") + states(b"2") + b" /Parent 16 0 R /AS /Off >>"),
        (20, widget(b"[50 570 150 590]") + text + b" /FT /Btn /Ff 65536 /T (submit) /MK << /CA (Reset) >>"
             b" /A << /S /ResetForm /Fields [(person) 14 0 R] >> >>"),
        (21, widget(b"[50 540 250 560]") + text + b" /FT /Ch /Ff 393216 /T (country)"
             b" /Opt [[(us) (United States)] [(ca) (Canada)]] /V (ca) >>"),
        (22, widget(b"[50 460 250 530]") + text + b" /FT /Ch /Ff 2097152 /T (toppings) /Opt [(Cheese) (Ham) (Olives)]"
             b" /V [(Cheese) (Olives)] /I [0 2] /TI 1 /DA (/Helv 10 Tf 0 g) >>"),
        (23, widget(b"[0 0 0 0]") + b" /FT /Sig /T (sig) /Lock 27 0 R /SV 28 0 R >>"),
        (25, widget(b"[50 700 70 720]", 30) + states(b"Yes") + b" /Parent 14 0 R /AS /Yes >>"),
        (26, b"<< /S /JavaScript /JS (event.value = 1;) >>"),
        (27, b"<< /Type /SigFieldLock /Action /Include /Fields [(name) (person.first)] /P 2 >>"),
        (28, b"<< /Type /SV /Filter /Adobe.PPKLite /Ff 1 >>"),
        (30, page(extra=b" /Annots [25 0 R]")),
    ]
    id0 = file_id("acroform-fields").hex().encode()
    return simple_file(objects, version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_acroform_filling() -> bytes:
    """12.7 interactive forms: the field set every viewer shell fills the same way, PDF 2.0, one page, every
    field merged with its widget. AcroForm 4 (12.7.3 Table 224): Fields, DA, DR (Helv 5, ZaDb 6). Fields
    (12.7.4 Tables 226-228, 12.7.5): 10 `name` text field (Ff 2 Required, MaxLen 20, V); 11 `code` comb text
    field (12.7.5.3 Table 229: Ff 16777216 Comb, MaxLen 5, V); 12 `ref` read-only text field (Ff 1, V);
    13 `agree` check box (12.7.5.2.3), on state Yes, V /Off; 14 `size` radio group (12.7.5.2.4, Ff 49152
    Radio + NoToggleToOff) with widgets 15-17 on states /S /M /L, V /M; 18 `fruit` single-select list box
    (12.7.5.4, Opt, V); 19 `country` combo box (Ff 131072, export/display pairs, V the export value); 20 `city`
    editable combo box (Ff 393216 Combo + Edit, V a typed value that is not an option); 21 `colors`
    multi-select list box (12.7.5.4 Table 230: Ff 2097152 MultiSelect, Opt, V, I)."""
    text = b" /AP << /N 7 0 R >>"

    def states(state: bytes) -> bytes:
        return b" /AP << /N << /%s 8 0 R /Off 9 0 R >> /D << /%s 8 0 R /Off 9 0 R >> >>" % (state, state)

    def widget(rect: bytes) -> bytes:
        return b"<< /Type /Annot /Subtype /Widget /Rect " + rect + b" /P 3 0 R /F 4"

    objects: list[tuple[int, bytes]] = [
        (1, catalog(b" /AcroForm 4 0 R")),
        (2, pages()),
        (3, page(extra=b" /Annots [10 0 R 11 0 R 12 0 R 13 0 R 15 0 R 16 0 R 17 0 R 18 0 R 19 0 R 20 0 R 21 0 R]")),
        (4, b"<< /Fields [10 0 R 11 0 R 12 0 R 13 0 R 14 0 R 18 0 R 19 0 R 20 0 R 21 0 R]"
            b" /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R /ZaDb 6 0 R >> >> >>"),
        (5, HELVETICA),
        (6, b"<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>"),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 200 20] /Resources << /Font << /Helv 5 0 R >> >>",
                   b"/Tx BMC EMC")),
        (8, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 20 20] /Resources << /Font << /ZaDb 6 0 R >> >>",
                   b"q BT /ZaDb 12 Tf 4 5 Td (4) Tj ET Q")),
        (9, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 20 20]", b"0 g 0 0 20 20 re S")),
        (10, widget(b"[50 700 250 720]") + text + b" /FT /Tx /T (name) /Ff 2 /MaxLen 20 /V (Ada) /DA (/Helv 12 Tf 0 g) >>"),
        (11, widget(b"[50 670 150 690]") + text + b" /FT /Tx /T (code) /Ff 16777216 /MaxLen 5 /V (12)"
             b" /DA (/Helv 12 Tf 0 g) >>"),
        (12, widget(b"[160 670 260 690]") + text + b" /FT /Tx /T (ref) /Ff 1 /V (R-1) /DA (/Helv 12 Tf 0 g) >>"),
        (13, widget(b"[50 640 70 660]") + states(b"Yes") + b" /FT /Btn /T (agree) /V /Off /AS /Off"
             b" /MK << /CA (4) >> >>"),
        (14, b"<< /FT /Btn /Ff 49152 /T (size) /V /M /Kids [15 0 R 16 0 R 17 0 R] >>"),
        (15, widget(b"[50 610 70 630]") + states(b"S") + b" /Parent 14 0 R /AS /Off >>"),
        (16, widget(b"[80 610 100 630]") + states(b"M") + b" /Parent 14 0 R /AS /M >>"),
        (17, widget(b"[110 610 130 630]") + states(b"L") + b" /Parent 14 0 R /AS /Off >>"),
        (18, widget(b"[50 530 250 600]") + text + b" /FT /Ch /T (fruit) /Opt [(Apple) (Banana) (Cherry)] /V (Apple)"
             b" /DA (/Helv 10 Tf 0 g) >>"),
        (19, widget(b"[50 500 250 520]") + text + b" /FT /Ch /Ff 131072 /T (country)"
             b" /Opt [[(us) (United States)] [(ca) (Canada)] [(mx) (Mexico)]] /V (us) /DA (/Helv 12 Tf 0 g) >>"),
        (20, widget(b"[50 470 250 490]") + text + b" /FT /Ch /Ff 393216 /T (city) /Opt [(Paris) (Rome)] /V (Lyon)"
             b" /DA (/Helv 12 Tf 0 g) >>"),
        (21, widget(b"[50 370 250 460]") + text + b" /FT /Ch /Ff 2097152 /T (colors) /Opt [(Red) (Green) (Blue)] /V (Red)"
             b" /I [0] /DA (/Helv 10 Tf 0 g) >>"),
    ]
    id0 = file_id("acroform-filling").hex().encode()
    return simple_file(objects, version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_acroform_xfa() -> bytes:
    """Annex K XFA forms (12.7.3 Table 224 XFA): one text field 10 merged with its widget, and an XFA entry
    that is an array of packets [(xdp:xdp) 11 (template) 12 (datasets) 13 (</xdp:xdp>) 14] (Annex K example
    1 shape). The catalog has no NeedsRendering (Table 29), so the XFA form is static. PDF 1.7."""
    objects: list[tuple[int, bytes]] = [
        (1, catalog(b" /AcroForm 4 0 R")),
        (2, pages()),
        (3, page(extra=b" /Annots [10 0 R]")),
        (4, b"<< /Fields [10 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R >> >>"
            b" /XFA [(xdp:xdp) 11 0 R (template) 12 0 R (datasets) 13 0 R (</xdp:xdp>) 14 0 R] >>"),
        (5, HELVETICA),
        (6, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 200 20] /Resources << /Font << /Helv 5 0 R >> >>",
                   b"/Tx BMC BT /Helv 12 Tf 2 5 Td (Ada) Tj ET EMC")),
        (10, b"<< /Type /Annot /Subtype /Widget /Rect [50 700 250 720] /P 3 0 R /F 4 /AP << /N 6 0 R >>"
             b" /FT /Tx /T (name) /V (Ada) >>"),
        (11, stream(b"", b'<xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">')),
        (12, stream(b"", b'<template xmlns="http://www.xfa.org/schema/xfa-template/3.3/"><subform name="form1">'
                         b'<field name="name"/></subform></template>')),
        (13, stream(b"", b'<xfa:datasets xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0/"><xfa:data>'
                         b'<form1><name>Ada</name></form1></xfa:data></xfa:datasets>')),
        (14, stream(b"", b"</xdp:xdp>")),
    ]
    return simple_file(objects)


XFA_HYBRID_TEMPLATE = (
    b'<template xmlns="http://www.xfa.org/schema/xfa-template/3.3/"><subform name="form1">'
    b'<field name="name"/>'
    b'<field name="city"><bind match="dataRef" ref="$record.address.city"/></field>'
    b'<field name="agree"><items><integer>1</integer><integer>0</integer></items></field>'
    b'<field name="notes"><bind match="none"/></field>'
    b'<subform><field name="phone"/></subform>'
    b'</subform></template>')


def xfa_hybrid_fields() -> list[tuple[int, bytes]]:
    """The AcroForm half of the hybrid XFA corpus files: non-terminal 10 form1[0] with kids name[0] (Ada), city[0] (Paris),
    agree[0] (check box, on state /1, checked), notes[0] (Draft) and the unnamed-subform container 15 #subform[0] with
    phone[0] (empty). Every terminal field is merged with its widget; text widgets share an empty appearance 6."""
    def text(num: int, parent: int, name: bytes, rect: bytes, value: bytes | None) -> tuple[int, bytes]:
        v = b"" if value is None else b" /V (" + value + b")"
        return (num, b"<< /Type /Annot /Subtype /Widget /Rect [" + rect + b"] /P 3 0 R /F 4 /AP << /N 6 0 R >>"
                     b" /Parent %d 0 R /FT /Tx /T (" % parent + name + b")" + v + b" >>")
    return [
        (5, HELVETICA),
        (6, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 200 20]", b"/Tx BMC EMC")),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 20 20]", b"0 g 4 4 12 12 re f")),
        (8, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 20 20]", b"")),
        (10, b"<< /T (form1[0]) /Kids [11 0 R 12 0 R 13 0 R 14 0 R 15 0 R] >>"),
        text(11, 10, b"name[0]", b"50 700 250 720", b"Ada"),
        text(12, 10, b"city[0]", b"50 670 250 690", b"Paris"),
        (13, b"<< /Type /Annot /Subtype /Widget /Rect [50 640 70 660] /P 3 0 R /F 4 /AP << /N << /1 7 0 R /Off 8 0 R >> >>"
             b" /AS /1 /Parent 10 0 R /FT /Btn /T (agree[0]) /V /1 >>"),
        text(14, 10, b"notes[0]", b"50 610 250 630", b"Draft"),
        (15, b"<< /T (#subform[0]) /Parent 10 0 R /Kids [16 0 R] >>"),
        text(16, 15, b"phone[0]", b"50 580 250 600", None),
    ]


def gen_xfa_hybrid() -> bytes:
    """Annex K hybrid XFA form (12.7.3 Table 224 XFA; XFA 3.3 data binding): the AcroForm fields of xfa_hybrid_fields and an
    XFA array of packets [(xdp:xdp) 20 (template) 21 (datasets) 22 (</xdp:xdp>) 23]. The template binds name by name, city
    through bind match="dataRef" ref="$record.address.city", agree with items 1/0, notes with match="none", and phone in an
    unnamed subform. The datasets packet 22 is Flate-encoded and holds the same values as the AcroForm, an empty-element
    phone, an xfa:dataNode="dataGroup" attribute and a dd:dataDescription. No NeedsRendering: a static form. PDF 1.7."""
    datasets = (
        b'<xfa:datasets xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0/">\n'
        b'  <xfa:data>\n'
        b'    <form1>\n'
        b'      <name>Ada</name>\n'
        b'      <address xfa:dataNode="dataGroup"><city>Paris</city></address>\n'
        b'      <agree>1</agree>\n'
        b'      <notes>Draft</notes>\n'
        b'      <phone/>\n'
        b'    </form1>\n'
        b'  </xfa:data>\n'
        b'  <dd:dataDescription xmlns:dd="http://ns.adobe.com/data-description/" dd:name="form1">'
        b'<form1><name/><address><city/></address></form1></dd:dataDescription>\n'
        b'</xfa:datasets>\n')
    objects: list[tuple[int, bytes]] = [
        (1, catalog(b" /AcroForm 4 0 R")),
        (2, pages()),
        (3, page(extra=b" /Annots [11 0 R 12 0 R 13 0 R 14 0 R 16 0 R]")),
        (4, b"<< /Fields [10 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R >> >>"
            b" /XFA [(xdp:xdp) 20 0 R (template) 21 0 R (datasets) 22 0 R (</xdp:xdp>) 23 0 R] >>"),
        *xfa_hybrid_fields(),
        (20, stream(b"", b'<xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">')),
        (21, stream(b"", XFA_HYBRID_TEMPLATE)),
        (22, stream(b"/Filter /FlateDecode", flate(datasets))),
        (23, stream(b"", b"</xdp:xdp>")),
    ]
    return simple_file(objects)


def gen_xfa_single_stream() -> bytes:
    """Annex K hybrid XFA form whose XFA entry is one Flate-encoded stream 20 holding the whole XDP document (12.7.3 Table 224
    XFA): an XML declaration, a config packet, the template of xfa-hybrid.pdf, the datasets packet and a trailing comment,
    with CR LF line ends throughout. The AcroForm fields are those of xfa-hybrid.pdf; the datasets packet holds the same
    values. No NeedsRendering: a static form. PDF 1.7."""
    xdp = (
        b'<?xml version="1.0" encoding="UTF-8"?>\r\n'
        b'<xdp:xdp xmlns:xdp="http://ns.adobe.com/xdp/">\r\n'
        b'<config xmlns="http://www.xfa.org/schema/xci/3.1/"><present><pdf><version>1.7</version></pdf></present></config>\r\n'
        + XFA_HYBRID_TEMPLATE + b'\r\n'
        b'<xfa:datasets xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0/">\r\n'
        b'<xfa:data>\r\n'
        b'<form1><name>Ada</name><address><city>Paris</city></address><agree>1</agree><notes>Draft</notes><phone/></form1>\r\n'
        b'</xfa:data>\r\n'
        b'</xfa:datasets>\r\n'
        b'<!-- localeSet, connectionSet and other packets would follow -->\r\n'
        b'</xdp:xdp>\r\n')
    objects: list[tuple[int, bytes]] = [
        (1, catalog(b" /AcroForm 4 0 R")),
        (2, pages()),
        (3, page(extra=b" /Annots [11 0 R 12 0 R 13 0 R 14 0 R 16 0 R]")),
        (4, b"<< /Fields [10 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R >> >> /XFA 20 0 R >>"),
        *xfa_hybrid_fields(),
        (20, stream(b"/Filter /FlateDecode", flate(xdp))),
    ]
    return simple_file(objects)


def gen_form_calculated() -> bytes:
    """12.6.3 Table 199 field triggers and 12.7.3 Table 224 CO: an order line whose calculated fields hold stale values, as a
    form filled without running its scripts leaves them. PDF 2.0, one page, every field a text field (12.7.5.3) merged with
    its widget, each with a stale appearance 7. AcroForm 4: Fields, DA, DR (Helv 5), CO [12 0 R 14 0 R]. 10 `qty` (V (3),
    format AFNumber_Format(0, 0, 0, 0, "", true)); 11 `price` (V (12.5), format AFNumber_Format(2, 0, 0, 0, "$", true));
    12 `amount` (Ff 1 ReadOnly, V (0), calculate AFSimple_Calculate("PRD", new Array("qty", "price")), the $ format);
    13 `shipping` (V (4.25), the $ format); 14 `total` (Ff 1, V (0), calculate AFSimple_Calculate("SUM", new Array("amount",
    "shipping")), the $ format). The calculate and format actions are ECMAScript actions (12.6.4.17) of the Acrobat AF
    functions; the correct values are amount 37.5 and total 41.75."""
    money = b"/F << /S /JavaScript /JS (AFNumber_Format\\(2, 0, 0, 0, \"$\", true\\);) >>"

    def field(num: int, y: int, name: bytes, extra: bytes, actions: bytes) -> tuple[int, bytes]:
        return (num, b"<< /Type /Annot /Subtype /Widget /Rect [150 %d 300 %d] /P 3 0 R /F 4 /AP << /N 7 0 R >>"
                     b" /FT /Tx /T (%s)%s /DA (/Helv 12 Tf 0 g) /Q 2 /AA << %s >> >>" % (y, y + 20, name, extra, actions))

    objects: list[tuple[int, bytes]] = [
        (1, catalog(b" /AcroForm 4 0 R")),
        (2, pages()),
        (3, page(contents=6, font=5, extra=b" /Annots [10 0 R 11 0 R 12 0 R 13 0 R 14 0 R]")),
        (4, b"<< /Fields [10 0 R 11 0 R 12 0 R 13 0 R 14 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R >> >>"
            b" /CO [12 0 R 14 0 R] >>"),
        (5, HELVETICA),
        (6, stream(b"", b"BT /F1 12 Tf 50 705 Td (Quantity) Tj 0 -30 Td (Price) Tj 0 -30 Td (Amount) Tj"
                        b" 0 -30 Td (Shipping) Tj 0 -30 Td (Total) Tj ET")),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 150 20] /Resources << /Font << /Helv 5 0 R >> >>",
                   b"/Tx BMC EMC")),
        field(10, 700, b"qty", b" /V (3)", b"/F << /S /JavaScript /JS (AFNumber_Format\\(0, 0, 0, 0, \"\", true\\);) >>"),
        field(11, 670, b"price", b" /V (12.5)", money),
        field(12, 640, b"amount", b" /Ff 1 /V (0)",
              b"/C << /S /JavaScript /JS (AFSimple_Calculate\\(\"PRD\", new Array\\(\"qty\", \"price\"\\)\\);) >> " + money),
        field(13, 610, b"shipping", b" /V (4.25)", money),
        field(14, 580, b"total", b" /Ff 1 /V (0)",
              b"/C << /S /JavaScript /JS (AFSimple_Calculate\\(\"SUM\", new Array\\(\"amount\", \"shipping\"\\)\\);) >> " + money),
    ]
    id0 = file_id("form-calculated").hex().encode()
    return simple_file(objects, version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def fdf_file(objects: list[tuple[int, bytes]], xref: bool = False) -> bytes:
    """12.7.8.2 FDF file structure: a %FDF-1.2 header (12.7.8.2.2), the body, an optional cross-reference table (12.7.8.1)
    and a trailer whose Root is the catalog (12.7.8.2.4, Table 244). Without ``xref`` the file ends as Acrobat writes it:
    the trailer and %%EOF, no table and no startxref."""
    buf = bytearray(b"%FDF-1.2\n%\xe2\xe3\xcf\xd3\n")
    offsets: dict[int, int] = {}
    for num, body in objects:
        offsets[num] = len(buf)
        buf += obj(num, body)
    if not xref:
        buf += b"trailer\n<< /Root 1 0 R >>\n%%EOF\n"
        return bytes(buf)
    start = len(buf)
    size = max(offsets) + 1
    buf += xref_table(offsets, size, b"<< /Size %d /Root 1 0 R >>" % size, 0)
    buf += b"startxref\n%d\n%%%%EOF\n" % start
    return bytes(buf)


def gen_form_data_fdf() -> bytes:
    """12.7.8 Forms data format, as an interactive PDF processor exports it: no cross-reference table (12.7.8.1). The
    FDF dictionary (Table 246) names the source file (F) and holds Fields (Table 249: a hierarchy through direct Kids,
    a text value, check box and radio button states, a combo box export value, two list box values, and a field the
    target form does not have) and Annots (12.7.8.3.4, Table 254: a text annotation with its pop-up and a highlight
    that replies to it, each with its 0-based Page). Fits FormDataFixture in the tests."""
    return fdf_file([
        (1, b"<< /FDF << /F (form.pdf) /Fields ["
            b" << /T (person) /Kids [ << /T (name) /V (Ada Lovelace) >> << /T (address) /Kids [ << /T (city) /V (London) >> ] >> ] >>"
            b" << /T (check) /V /Yes >> << /T (radio) /V /Blue >> << /T (combo) /V (ca) >>"
            b" << /T (list) /V [ (Olives) (Peppers) ] >> << /T (unknown) /V (not in the form) >> ]"
            b" /Annots [ 2 0 R 3 0 R 4 0 R ] >> >>"),
        (2, b"<< /Type /Annot /Subtype /Text /Rect [300 700 320 720] /Page 0 /NM (note-1) /T (Ada)"
            b" /Contents (Check the totals.) /C [1 1 0] /F 28 /Name /Comment /M (D:20250101120000Z) /Popup 3 0 R >>"),
        (3, b"<< /Type /Annot /Subtype /Popup /Rect [320 600 500 700] /Page 0 /Parent 2 0 R /Open false /F 28 >>"),
        (4, b"<< /Type /Annot /Subtype /Highlight /Rect [72 740 272 760] /Page 0 /NM (highlight-1) /T (Bob)"
            b" /Contents (Agreed.) /C [1 1 0] /F 4 /QuadPoints [72 760 272 760 72 740 272 740] /IRT 2 0 R >>"),
    ])


XFDF_SAMPLE = """<?xml version="1.0" encoding="UTF-8"?>
<xfdf xmlns="http://ns.adobe.com/xfdf/" xml:space="preserve">
  <f href="form.pdf"/>
  <ids original="0123456789ABCDEF0123456789ABCDEF" modified="FEDCBA9876543210FEDCBA9876543210"/>
  <fields>
    <field name="person">
      <field name="name">
        <value>Ada Lovelace</value>
      </field>
      <field name="address">
        <field name="city">
          <value>London</value>
        </field>
      </field>
    </field>
    <field name="check">
      <value>Yes</value>
    </field>
    <field name="radio">
      <value>Blue</value>
    </field>
    <field name="combo">
      <value>ca</value>
    </field>
    <field name="list">
      <value>Olives</value>
      <value>Peppers</value>
    </field>
    <field name="unknown">
      <value>not in the form</value>
    </field>
  </fields>
  <annots>
    <text page="0" rect="300,700,320,720" name="note-1" title="Ada" subject="Comment" color="#FFFF00" date="D:20250101120000Z" creationdate="D:20250101115500Z" flags="print,nozoom,norotate" icon="Comment">
      <contents>Check the totals.</contents>
      <popup page="0" rect="320,600,500,700" open="no" flags="print,nozoom,norotate"/>
    </text>
    <text page="0" rect="300,700,320,720" name="reply-1" title="Bob" color="#FFFF00" flags="print,nozoom,norotate" icon="Comment" inreplyto="note-1">
      <contents>Done.</contents>
    </text>
    <highlight page="0" rect="72,740,272,760" name="highlight-1" title="Bob" color="#FFFF00" flags="print" coords="72,760,272,760,72,740,272,740">
      <contents-richtext><body xmlns="http://www.w3.org/1999/xhtml"><p>Agreed, <b>see</b> page 2.</p></body></contents-richtext>
    </highlight>
    <ink page="0" rect="98,98,142,132" name="ink-1" title="Ada" color="#FF0000" width="2" flags="print">
      <inklist>
        <gesture>100,100;120,130;140,100</gesture>
      </inklist>
    </ink>
  </annots>
</xfdf>
"""


def gen_form_data_xfdf() -> bytes:
    """XFDF (ISO 19444-1; Adobe XFDF 3.0) in the shape of Adobe's samples: the same field values as form-data.fdf as nested
    field elements, and markup annotations: a text note with its pop-up, a reply to it named by inreplyto, a highlight
    with rich text contents, and an ink annotation with one gesture. UTF-8, no byte order mark."""
    return XFDF_SAMPLE.encode("utf-8")


HOCR_SAMPLE = """<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE html PUBLIC "-//W3C//DTD XHTML 1.0 Transitional//EN" "http://www.w3.org/TR/xhtml1/DTD/xhtml1-transitional.dtd">
<html xmlns="http://www.w3.org/1999/xhtml" xml:lang="en" lang="en">
 <head>
  <title></title>
  <meta http-equiv="Content-Type" content="text/html;charset=utf-8"/>
  <meta name='ocr-system' content='tesseract 5.3.0' />
  <meta name='ocr-capabilities' content='ocr_page ocr_carea ocr_par ocr_line ocrx_word ocrp_wconf'/>
 </head>
 <body>
  <div class='ocr_page' id='page_1' title='image "scan.png"; bbox 0 0 2480 3508; ppageno 0; scan_res 300 300'>
   <div class='ocr_carea' id='block_1_1' title="bbox 300 400 1200 520">
    <p class='ocr_par' id='par_1_1' lang='eng' title="bbox 300 400 1200 520">
     <span class='ocr_line' id='line_1_1' title="bbox 300 400 1200 450; baseline 0 -10; x_size 50; x_descenders 10; x_ascenders 12">
      <span class='ocrx_word' id='word_1_1' title='bbox 300 400 520 450; x_wconf 96'>Invoice</span>
      <span class='ocrx_word' id='word_1_2' title='bbox 540 400 700 450; x_wconf 91'><strong>No.</strong></span>
      <span class='ocrx_word' id='word_1_3' title='bbox 720 400 800 450; x_wconf 42'>A&amp;B</span>
     </span>
     <span class='ocr_line' id='line_1_2' title="bbox 300 470 1200 520; textangle 90; x_size 50">
      <span class='ocrx_word' id='word_1_4' title='bbox 300 470 340 520; x_wconf 88'>vertical</span>
     </span>
    </p>
   </div>
  </div>
 </body>
</html>
"""


def gen_ocr_page_hocr() -> bytes:
    """hOCR 1.2 in the shape Tesseract 5 writes (tesseract scan.png out hocr), cut down to one page of two lines: an
    ocr_page with bbox, ocr_carea and ocr_par (lang eng), ocr_line elements with baseline and x_size, the second with
    textangle 90, and ocrx_word elements with bbox and x_wconf, one wrapped in strong and one with an entity. XHTML 1.0,
    UTF-8, no byte order mark. Issue #649."""
    return HOCR_SAMPLE.encode("utf-8")


ALTO_SAMPLE = """<?xml version="1.0" encoding="UTF-8"?>
<alto xmlns="http://www.loc.gov/standards/alto/ns-v2#" xmlns:xlink="http://www.w3.org/1999/xlink">
  <Description>
    <MeasurementUnit>pixel</MeasurementUnit>
    <sourceImageInformation><fileName>scan.tif</fileName></sourceImageInformation>
    <OCRProcessing ID="OCR_0"><ocrProcessingStep><processingSoftware><softwareCreator>ABBYY</softwareCreator><softwareName>ABBYY FineReader Engine</softwareName><softwareVersion>12</softwareVersion></processingSoftware></ocrProcessingStep></OCRProcessing>
  </Description>
  <Styles><TextStyle ID="font0" FONTFAMILY="Times New Roman" FONTSIZE="11"/></Styles>
  <Layout>
    <Page ID="Page1" PHYSICAL_IMG_NR="1" HEIGHT="3300" WIDTH="2550">
      <TopMargin HPOS="0" VPOS="0" WIDTH="2550" HEIGHT="200"/>
      <PrintSpace HPOS="200" VPOS="200" WIDTH="2150" HEIGHT="2900">
        <TextBlock ID="TB1" HPOS="200" VPOS="200" WIDTH="1000" HEIGHT="120" LANG="de">
          <TextLine HPOS="200" VPOS="200" WIDTH="1000" HEIGHT="50">
            <String STYLEREFS="font0" HPOS="200" VPOS="200" WIDTH="240" HEIGHT="50" CONTENT="Rechnung" WC="0.97"/>
            <SP HPOS="440" VPOS="200" WIDTH="20"/>
            <String HPOS="460" VPOS="200" WIDTH="120" HEIGHT="50" CONTENT="Nr." WC="0.81"/>
            <SP HPOS="580" VPOS="200" WIDTH="20"/>
            <String HPOS="600" VPOS="200" WIDTH="100" HEIGHT="50" CONTENT="17&amp;4"/>
            <HYP CONTENT="-"/>
          </TextLine>
          <TextLine HPOS="200" VPOS="270" WIDTH="1000" HEIGHT="50" LANG="en">
            <String HPOS="200" VPOS="270" WIDTH="200" HEIGHT="50" CONTENT="Invoice"/>
          </TextLine>
        </TextBlock>
      </PrintSpace>
    </Page>
  </Layout>
</alto>
"""


def gen_ocr_page_alto() -> bytes:
    """ALTO 2 (http://www.loc.gov/standards/alto/ns-v2#) in the shape ABBYY FineReader writes, pixel units, cut down to one
    page: Description with MeasurementUnit and OCRProcessing, Styles, a Page with WIDTH and HEIGHT, TopMargin, PrintSpace,
    one TextBlock (LANG de) of two TextLines (the second LANG en) whose String elements carry HPOS, VPOS, WIDTH, HEIGHT,
    CONTENT and WC, with SP and HYP between them and an entity in one CONTENT. UTF-8. Issue #649."""
    return ALTO_SAMPLE.encode("utf-8")


SVG_FEATURES = """<?xml version="1.0" encoding="UTF-8"?>
<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="200" height="120" viewBox="0 0 200 120">
  <defs>
    <linearGradient id="lin" x1="0" y1="0" x2="1" y2="0" spreadMethod="reflect">
      <stop offset="0" stop-color="#0a5fff"/>
      <stop offset="1" stop-color="white" stop-opacity="0.5"/>
    </linearGradient>
    <radialGradient id="rad" href="#lin" cx="0.5" cy="0.5" r="0.5" fx="0.3" fy="0.3"/>
    <pattern id="dots" width="10" height="10" patternUnits="userSpaceOnUse">
      <circle cx="5" cy="5" r="2" fill="crimson"/>
    </pattern>
    <clipPath id="clip" clipPathUnits="objectBoundingBox"><circle cx="0.5" cy="0.5" r="0.5"/></clipPath>
    <mask id="mask"><rect width="200" height="120" fill="white"/><circle cx="160" cy="90" r="10" fill="black"/></mask>
    <symbol id="tick" viewBox="0 0 10 10"><path d="M1 5l3 3 5-7" fill="none" stroke="green" stroke-width="2"/></symbol>
  </defs>
  <rect width="200" height="120" fill="url(#lin)"/>
  <circle cx="40" cy="40" r="30" fill="url(#rad)" stroke="navy" stroke-width="2" stroke-dasharray="4 2"/>
  <rect x="80" y="10" width="50" height="50" fill="url(#dots)" clip-path="url(#clip)"/>
  <g opacity="0.7" transform="translate(140 10) rotate(10)">
    <ellipse cx="20" cy="20" rx="20" ry="10" fill="orange"/>
    <polygon points="0,40 40,40 20,10" fill="purple" fill-rule="evenodd"/>
  </g>
  <path d="M10 100 Q 40 70 70 100 T 130 100 A 20 20 0 0 1 150 80" fill="none" stroke="black" stroke-linecap="round"/>
  <rect x="140" y="70" width="40" height="40" fill="teal" mask="url(#mask)" style="mix-blend-mode: multiply"/>
  <use xlink:href="#tick" x="10" y="60" width="20" height="20"/>
  <text x="100" y="115" font-family="sans-serif" font-size="10" text-anchor="middle">SVG <tspan font-weight="bold" fill="red">import</tspan></text>
</svg>
"""

SVG_STYLED = """<svg xmlns="http://www.w3.org/2000/svg" width="120" height="60">
  <style type="text/css"><![CDATA[
    /* type, class, id, attribute, descendant and child selectors */
    rect { fill: #cccccc; stroke: black }
    .warn { fill: orange !important }
    #main { stroke-width: 3 }
    g.row > rect[data-state="on"] { fill: lime }
    g text { font: italic bold 12px serif; fill: #333 }
    rect:first-child { stroke: blue }
    @media print { rect { fill: white } }
  ]]></style>
  <g class="row">
    <rect x="5" y="5" width="20" height="20"/>
    <rect x="30" y="5" width="20" height="20" data-state="on"/>
    <rect id="main" class="warn" x="55" y="5" width="20" height="20" style="fill: red"/>
    <text x="5" y="50">Styled</text>
  </g>
</svg>
"""


def gen_svg_features() -> bytes:
    """An SVG 1.1 image using every element group the importer supports (issue #643): gradients with href inheritance,
    reflect spread and stop opacity, a tiling pattern, a clip path in bounding box units, a luminance mask, group opacity
    with transforms, path data with quadratic, smooth and arc commands, a blend mode, use of a symbol, and text."""
    return SVG_FEATURES.encode("utf-8")


def gen_svg_styled() -> bytes:
    """An SVG styled by a style sheet (issue #643): type, class, id, attribute, descendant and child selectors,
    :first-child, !important against the style attribute, the font shorthand, and an @media block the importer skips."""
    return SVG_STYLED.encode("utf-8")


def gen_metadata_xmp() -> bytes:
    return simple_file([
        (1, catalog(b" /Metadata 4 0 R")),
        (2, pages()),
        (3, page()),
        (4, stream(b"/Type /Metadata /Subtype /XML", XMP)),
        (5, b"<< /Title (Broadside) >>"),
    ], trailer_extra=b" /Info 5 0 R")


def gen_info_dictionary() -> bytes:
    """14.3.3 Table 349: every key, a custom key, Trapped as a name; 7.9.4 dates with an offset, with Z and in the
    legacy form with the terminating apostrophe (NOTE 2); 7.9.2.2 a UTF-16BE title with its byte order marker."""
    title = b"\xfe\xff" + "Broadside – Info".encode("utf-16-be")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page()),
        (4, b"<< /Title <" + title.hex().upper().encode() + b"> /Author (Ada Lovelace) /Subject (Document information)"
            b" /Keywords (info, metadata) /Creator (generate.py) /Producer (Broadside corpus)"
            b" /CreationDate (D:20140314124211+01'00) /ModDate (D:20140924212303Z) /Trapped /True"
            b" /Printed (D:19981223195200-08'00') /Department (Corpus) >>"),
    ], trailer_extra=b" /Info 4 0 R")


XMP_FORMS = (b'<?xpacket begin="\xef\xbb\xbf" id="W5M0MpCehiHzreSzNTczkc9d"?>\n'
             b'<x:xmpmeta xmlns:x="adobe:ns:meta/">\n'
             b' <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">\n'
             b'  <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/"'
             b' xmlns:xmp="http://ns.adobe.com/xap/1.0/" pdf:Producer="Broadside corpus"'
             b' xmp:CreateDate="2014-09-24T21:23:03+02:00">\n'
             b'   <pdf:Keywords>xmp, forms</pdf:Keywords>\n'
             b'  </rdf:Description>\n'
             b'  <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/"'
             b' xmlns:ex="http://example.com/broadside/">\n'
             b'   <dc:title><rdf:Alt><rdf:li xml:lang="x-default">XMP forms</rdf:li>'
             b'<rdf:li xml:lang="de">XMP-Formen</rdf:li></rdf:Alt></dc:title>\n'
             b'   <dc:creator><rdf:Seq><rdf:li>Ada Lovelace</rdf:li><rdf:li>Grace Hopper</rdf:li></rdf:Seq></dc:creator>\n'
             b'   <dc:subject><rdf:Bag><rdf:li>pdf</rdf:li><rdf:li>xmp</rdf:li></rdf:Bag></dc:subject>\n'
             b'   <ex:Resource rdf:parseType="Resource"><ex:Name>parseType</ex:Name><ex:Count>2</ex:Count></ex:Resource>\n'
             b'  </rdf:Description>\n'
             b'  <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"'
             b' xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/"'
             b' pdfaid:part="2" pdfaid:conformance="B" pdfuaid:part="1">\n'
             b'   <xmpMM:DocumentID>uuid:6b1f3c2e-69a0-4c6b-9d1e-000000000069</xmpMM:DocumentID>\n'
             b'   <xmpMM:InstanceID>uuid:6b1f3c2e-69a0-4c6b-9d1e-000000000070</xmpMM:InstanceID>\n'
             b'  </rdf:Description>\n'
             b' </rdf:RDF>\n'
             b'</x:xmpmeta>\n'
             + b' ' * 2048 + b'\n'
             b'<?xpacket end="w"?>')


def gen_metadata_xmp_forms() -> bytes:
    """14.3.2 metadata stream; ISO 16684-1 7.3 packet wrapper with padding, 7.5-7.7 attribute and element forms,
    arrays of the three kinds, a language alternative, a parseType="Resource" structure, several rdf:Description."""
    return simple_file([
        (1, catalog(b" /Metadata 4 0 R")),
        (2, pages()),
        (3, page()),
        (4, stream(b"/Type /Metadata /Subtype /XML", XMP_FORMS)),
    ])


def gen_viewer_preferences() -> bytes:
    """12.2 Tables 147 and 148: every viewer preference with a value other than its default, Enforce (PDF 2.0);
    7.7.2 Table 29 PageLayout and PageMode."""
    id0 = file_id("viewer-preferences").hex().encode()
    prefs = (b"<< /HideToolbar true /HideMenubar true /HideWindowUI true /FitWindow true /CenterWindow true"
             b" /DisplayDocTitle true /NonFullScreenPageMode /UseOutlines /Direction /R2L /ViewArea /MediaBox"
             b" /ViewClip /BleedBox /PrintArea /TrimBox /PrintClip /ArtBox /PrintScaling /None"
             b" /Duplex /DuplexFlipLongEdge /PickTrayByPDFSize true /PrintPageRange [1 1 1 1] /NumCopies 2"
             b" /Enforce [/PrintScaling] >>")
    return simple_file([
        (1, catalog(b" /ViewerPreferences " + prefs + b" /PageLayout /TwoPageRight /PageMode /UseOC")),
        (2, pages()),
        (3, page()),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_catalog_version_extensions() -> bytes:
    """7.7.2 Table 29 Version later than the header; 7.12 Tables 48-49 developer extensions as a dictionary and, in
    PDF 2.0, as an array (the ISO/TS 32001 declaration); 12.11 Tables 273-274 Requirements; 14.4 distinct IDs."""
    id0 = file_id("catalog-version-extensions").hex().encode()
    id1 = hashlib.md5(b"broadside-corpus:catalog-version-extensions:changed").hexdigest().encode()
    extra = (b" /Version /2.0 /Extensions << /Type /Extensions /ADBE << /BaseVersion /1.7 /ExtensionLevel 3 >>"
             b" /ISO_ [<< /Type /DeveloperExtensions /BaseVersion /2.0 /ExtensionLevel 32001 /ExtensionRevision (:2022)"
             b" /URL (https://www.iso.org/standard/45874.html) >>] >>"
             b" /Requirements [<< /Type /Requirement /S /EnableJavaScripts /Penalty 50 /RH << /Type /ReqHandler /S /NoOp >> >>]")
    return simple_file([
        (1, catalog(extra)),
        (2, pages()),
        (3, page()),
    ], version="1.7", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id1))


def gen_page_labels() -> bytes:
    """12.4.2 Table 161: page label ranges of every numbering style, St, P, a prefix-only range; 7.9.7 a number tree
    whose root holds Nums."""
    count = 12
    kids = list(range(3, 3 + count))
    labels = (b" /PageLabels << /Nums [0 << /S /r >> 3 << /S /D >> 5 << /Type /PageLabel /S /R /St 4 >>"
              b" 7 << /S /A /St 26 >> 9 << /S /a /St 52 /P (A-) >> 11 << /P (Cover) >>] >>")
    return simple_file([
        (1, catalog(labels)),
        (2, pages(kids=kids)),
    ] + [(k, page()) for k in kids])
# ---------------------------------------------------------------------------
# Optional content, files, associated files, object metadata, declarations (issue #76)
# ---------------------------------------------------------------------------


def gen_optional_content() -> bytes:
    """8.11: four groups (A, B in D's OFF, C with Intent Design, D2 with a View usage OFF but no AS),
    OCMD 9 (/OCGs [A B] /P /AllOff) and OCMD 10 (/VE [/Or A [/Not B]]), content sections /OC /a, /m1, /m2
    and /a nested in /b, a form XObject with /OC B, an annotation with /OC C; D carries Order (a label and
    an unlabelled nested array), RBGroups and Locked; Configs has one alternate configuration
    (8.11.4.3 Table 99: BaseState OFF, ON [C], Intent All). D2 also has a Print usage (PrintState OFF) that D's only AS entry
    (Event Print, Category [Print], 8.11.4.4) applies when printing, and a last section /OC /d2 paints at x 100 (visible on screen,
    hidden in print)."""
    content = (b"/OC /a BDC 0 0 10 10 re f EMC\n"
               b"/OC /m1 BDC 20 0 10 10 re f EMC\n"
               b"/OC /m2 BDC 40 0 10 10 re f EMC\n"
               b"/OC /b BDC /OC /a BDC 60 0 10 10 re f EMC EMC\n"
               b"/Fm Do\n"
               b"/OC /d2 BDC 100 0 10 10 re f EMC\n")
    ocprops = (b" /OCProperties << /OCGs [5 0 R 6 0 R 7 0 R 8 0 R]"
               b" /D << /Name (Default) /Creator (Broadside corpus) /OFF [6 0 R]"
               b" /Order [5 0 R [(Labelled) 6 0 R 7 0 R] [8 0 R]] /RBGroups [[5 0 R 6 0 R]] /Locked [7 0 R]"
               b" /AS [<< /Event /Print /Category [/Print] /OCGs [8 0 R] >>] >>"
               b" /Configs [<< /Name (Only C) /BaseState /OFF /ON [7 0 R] /Intent /All /ListMode /VisiblePages >>] >>")
    return simple_file([
        (1, catalog(ocprops)),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << /Properties << /a 5 0 R /b 6 0 R /m1 9 0 R /m2 10 0 R /d2 8 0 R >>"
                       b" /XObject << /Fm 11 0 R >> >> /Annots [12 0 R]")),
        (4, stream(b"", content)),
        (5, b"<< /Type /OCG /Name (A) >>"),
        (6, b"<< /Type /OCG /Name (B) >>"),
        (7, b"<< /Type /OCG /Name (C) /Intent /Design /Usage << /CreatorInfo << /Creator (Broadside) /Subtype /Technical >> >> >>"),
        (8, b"<< /Type /OCG /Name (D2) /Usage << /View << /ViewState /OFF >> /Print << /PrintState /OFF >> /Zoom << /min 1.5 >> >> >>"),
        (9, b"<< /Type /OCMD /OCGs [5 0 R 6 0 R] /P /AllOff >>"),
        (10, b"<< /Type /OCMD /VE [/Or 5 0 R [/Not 6 0 R]] >>"),
        (11, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10] /OC 6 0 R", b"80 0 10 10 re f")),
        (12, b"<< /Type /Annot /Subtype /Square /Rect [100 100 200 200] /OC 7 0 R >>"),
    ])


def gen_optional_content_pages() -> bytes:
    """8.11.4: three pages, each using its own optional content group, for merging and splitting by page.
    Page 1 draws a section /OC /base (Base), page 2 a section /OC /notes (Notes, OFF in D, with a Zoom usage),
    page 3 has a Square annotation with /OC Draft; Unused is used by no page (OFF in D). D (8.11.4.3 Table 99)
    carries Name, Order [Base [Notes Draft] [(Extras) Unused]] (Notes and Draft as Base's sublayers), RBGroups
    [[Notes Draft]], Locked [Draft] and AS [View event, OCGs [Base Notes], Category [/Zoom]] (8.11.4.4 Table 101);
    Configs has one alternate configuration (Review: BaseState OFF, ON [Notes Draft])."""
    ocprops = (b" /OCProperties << /OCGs [9 0 R 10 0 R 11 0 R 12 0 R]"
               b" /D << /Name (Layers) /OFF [10 0 R 12 0 R] /Order [9 0 R [10 0 R 11 0 R] [(Extras) 12 0 R]]"
               b" /RBGroups [[10 0 R 11 0 R]] /Locked [11 0 R]"
               b" /AS [<< /Event /View /OCGs [9 0 R 10 0 R] /Category [/Zoom] >>] >>"
               b" /Configs [<< /Name (Review) /BaseState /OFF /ON [10 0 R 11 0 R] >>] >>")
    return simple_file([
        (1, catalog(ocprops)),
        (2, pages([3, 5, 7])),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Properties << /base 9 0 R >> >>")),
        (4, stream(b"", b"/OC /base BDC 0 0 10 10 re f EMC\n")),
        (5, page(contents=6, resources=False, extra=b" /Resources << /Properties << /notes 10 0 R >> >>")),
        (6, stream(b"", b"/OC /notes BDC 20 0 10 10 re f EMC\n")),
        (7, page(extra=b" /Annots [8 0 R]")),
        (8, b"<< /Type /Annot /Subtype /Square /Rect [100 100 200 200] /OC 11 0 R >>"),
        (9, b"<< /Type /OCG /Name (Base) >>"),
        (10, b"<< /Type /OCG /Name (Notes) /Usage << /Zoom << /min 2 >> >> >>"),
        (11, b"<< /Type /OCG /Name (Draft) >>"),
        (12, b"<< /Type /OCG /Name (Unused) >>"),
    ])


def gen_optional_content_pattern() -> bytes:
    """8.11.3.2 optional content inside a tiling pattern's cell (8.7.3.1, issue #750). One 200 x 200 page; groups Shown (ON)
    and Hidden (OFF in D). Pattern /P (PaintType 1, BBox [0 0 20 20], XStep and YStep 20) has its own Resources with the
    property lists /s (Shown) and /h (Hidden); its cell paints a blue 10 x 10 square in /OC /s and a red one beside it in
    /OC /h, so only blue squares show. The page fills 20 20 160 160 with the pattern."""
    cell = (b"/OC /s BDC 0 0 1 rg 0 0 10 10 re f EMC\n"
            b"/OC /h BDC 1 0 0 rg 10 10 10 10 re f EMC\n")
    return simple_file([
        (1, catalog(b" /OCProperties << /OCGs [5 0 R 6 0 R] /D << /OFF [6 0 R] >> >>")),
        (2, pages()),
        (3, page(mediabox=b"[0 0 200 200]", contents=4, resources=False,
                 extra=b" /Resources << /Pattern << /P 7 0 R >> >>")),
        (4, stream(b"", b"/Pattern cs /P scn 20 20 160 160 re f\n")),
        (5, b"<< /Type /OCG /Name (Shown) >>"),
        (6, b"<< /Type /OCG /Name (Hidden) >>"),
        (7, stream(b"/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 20 20] /XStep 20 /YStep 20"
                   b" /Resources << /Properties << /s 5 0 R /h 6 0 R >> >>", cell)),
    ], version="1.5")


def gen_optional_content_type3() -> bytes:
    """8.11.3.2 optional content inside a Type 3 glyph description (9.6.4, issue #750). Two 200 x 200 pages share Type 3
    font 5, which has no Resources (Table 110: names resolve in the resources of the page that shows it). Glyph a (d0)
    paints its left half and, in /OC /L, its right half. Page 1 maps /L to Hidden (OFF in D), page 2 to Shown (ON), so page 1
    shows a half-width bar and page 2 a square. Each page shows (a) at 100 pt from (50, 50)."""
    glyph = b"1000 0 d0 0 0 500 1000 re f /OC /L BDC 500 0 500 1000 re f EMC"
    content = b"BT /T 100 Tf 50 50 Td (a) Tj ET\n"
    return simple_file([
        (1, catalog(b" /OCProperties << /OCGs [8 0 R 9 0 R] /D << /OFF [9 0 R] >> >>")),
        (2, pages([3, 4])),
        (3, page(mediabox=b"[0 0 200 200]", contents=6, resources=False,
                 extra=b" /Resources << /Font << /T 5 0 R >> /Properties << /L 9 0 R >> >>")),
        (4, page(mediabox=b"[0 0 200 200]", contents=6, resources=False,
                 extra=b" /Resources << /Font << /T 5 0 R >> /Properties << /L 8 0 R >> >>")),
        (5, b"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1000 1000] /FontMatrix [0.001 0 0 0.001 0 0]"
            b" /CharProcs << /a 7 0 R >> /Encoding << /Type /Encoding /Differences [97 /a] >>"
            b" /FirstChar 97 /LastChar 97 /Widths [1000] >>"),
        (6, stream(b"", content)),
        (7, stream(b"", glyph)),
        (8, b"<< /Type /OCG /Name (Shown) >>"),
        (9, b"<< /Type /OCG /Name (Hidden) >>"),
    ], version="1.5")

def utf16_text(text: str) -> bytes:
    """7.9.2.2 text string as a hexadecimal string: FEFF byte order mark, then UTF-16BE."""
    return b"<FEFF" + text.encode("utf-16-be").hex().upper().encode() + b">"


def gen_embedded_files() -> bytes:
    """7.11.3-7.11.4 and 7.7.4 EmbeddedFiles: two file specifications in the name tree. hello.txt has
    Subtype text/plain and Params Size, CreationDate, ModDate and CheckSum (the MD5 of the data, Table 45);
    data.csv has a non-ASCII UF, Desc, a Flate-encoded stream and one related file (RF, 7.11.4.2)."""
    hello = b"Hello, world!"
    csv = b"name,value\nalpha,1\nbeta,2\n"
    return simple_file([
        (1, catalog(b" /Names << /EmbeddedFiles 4 0 R >>")),
        (2, pages()),
        (3, page()),
        (4, b"<< /Names [(data.csv) 5 0 R (hello.txt) 7 0 R] >>"),
        (5, b"<< /Type /Filespec /F (data.csv) /UF " + utf16_text("d\u00e4t\u00e4.csv") + b" /Desc (Comma-separated data)"
            b" /EF << /F 6 0 R /UF 6 0 R >> /RF << /F 9 0 R /UF 9 0 R >> >>"),
        (6, stream(b"/Type /EmbeddedFile /Subtype /text#2Fcsv /Filter /FlateDecode /Params << /Size %d >>" % len(csv), flate(csv))),
        (7, b"<< /Type /Filespec /F (hello.txt) /UF (hello.txt) /EF << /F 8 0 R /UF 8 0 R >> >>"),
        (8, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain /Params << /Size %d /CreationDate (D:20240102030405Z)"
                   b" /ModDate (D:20240607080910+02'00) /CheckSum <%s> >>" % (len(hello), hashlib.md5(hello).hexdigest().encode()),
                   hello)),
        (9, b"[(data.schema) 10 0 R]"),
        (10, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain", b"name:text,value:int")),
    ])


def gen_collection_portfolio() -> bytes:
    """12.3.5 portable collection: Collection with View D, initial document D, Schema (S, D, N, F, Size fields
    with O, V and E), Sort (S array, short A array), Colors, Split and a Folders tree (root ID 0 with Free,
    child ID 1); EmbeddedFiles keys <1>report.txt (in folder 1) and notes.txt (root folder); collection items
    with a subitem (7.11.6, Tables 46 and 47)."""
    collection = (b"<< /Type /Collection /View /D /D (notes.txt)"
                  b" /Schema << /Type /CollectionSchema"
                  b" /name << /Type /CollectionField /Subtype /S /N (Name) /O 0 >>"
                  b" /date << /Type /CollectionField /Subtype /D /N (Date) /O 1 >>"
                  b" /pages << /Type /CollectionField /Subtype /N /N (Pages) /O 2 /V false >>"
                  b" /fname << /Type /CollectionField /Subtype /F /N (File) /O 3 /E true >>"
                  b" /size << /Type /CollectionField /Subtype /Size /N (Size) /O 4 >> >>"
                  b" /Sort << /Type /CollectionSort /S [/date /name] /A [false] >>"
                  b" /Colors << /Background [1 1 1] /CardBackground [0.9 0.9 0.9] /CardBorder [0 0 0]"
                  b" /PrimaryText [0 0 0] /SecondaryText [0.5 0.5 0.5] >>"
                  b" /Split << /Direction /V /Position 30 >> /Folders 10 0 R >>")
    return simple_file([
        (1, catalog(b" /Names << /EmbeddedFiles << /Names [(<1>report.txt) 5 0 R (notes.txt) 7 0 R] >> >> /Collection 9 0 R")),
        (2, pages()),
        (3, page()),
        (5, b"<< /Type /Filespec /F (report.txt) /UF (report.txt) /EF << /F 12 0 R >> /CI 6 0 R >>"),
        (6, b"<< /Type /CollectionItem /name << /Type /CollectionSubitem /D (Quarterly report) /P (Q1: ) >>"
            b" /date (D:20240301000000Z) /pages 3 >>"),
        (7, b"<< /Type /Filespec /F (notes.txt) /UF (notes.txt) /EF << /F 13 0 R >> /CI 8 0 R >>"),
        (8, b"<< /Type /CollectionItem /name (Notes) /pages 1 >>"),
        (9, collection),
        (10, b"<< /Type /Folder /ID 0 /Name (Portfolio) /Child 11 0 R /Free [2 10] >>"),
        (11, b"<< /Type /Folder /ID 1 /Name (Reports) /Parent 10 0 R /Desc (Quarterly reports) >>"),
        (12, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain", b"Revenue up.")),
        (13, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain", b"Remember the milk.")),
    ])


def gen_collection_folders_nested() -> bytes:
    """12.3.5 portable collection with nested folders, in the shape PdfDocument.CreateCollection writes: View /T,
    Schema (from S, received D, amount N, file F, size Size, O 0 to 4), Sort with S and A arrays (Table 156),
    D naming a file in the root folder, and a PDF 2.0 Folders tree (12.3.5.2, Table 159): root ID 0 with
    Free [4 2147483647]; children Estimates (ID 2) and Photos (ID 1) linked by Next in name order, each with
    Parent; Photos has a child Exterior (ID 3). EmbeddedFiles keys <2>estimate.txt, <3>roof.txt and
    claim.txt (root folder). Collection items (7.11.6, Tables 46 and 47) are indirect, with a text subitem
    prefix, a date, an integer and a real. A PDF 2.0 trailer has an ID (7.5.5)."""
    collection = (b"<< /Type /Collection /View /T /D (claim.txt)"
                  b" /Schema << /Type /CollectionSchema"
                  b" /from << /Type /CollectionField /Subtype /S /N (From) /O 0 /V true /E false >>"
                  b" /received << /Type /CollectionField /Subtype /D /N (Received) /O 1 /V true /E false >>"
                  b" /amount << /Type /CollectionField /Subtype /N /N (Amount) /O 2 /V true /E true >>"
                  b" /file << /Type /CollectionField /Subtype /F /N (File) /O 3 /V true /E false >>"
                  b" /size << /Type /CollectionField /Subtype /Size /N (Size) /O 4 /V false /E false >> >>"
                  b" /Sort << /Type /CollectionSort /S [/received /from] /A [false false] >>"
                  b" /Folders 10 0 R >>")
    return simple_file([
        (1, catalog(b" /Names << /EmbeddedFiles << /Names [(<2>estimate.txt) 5 0 R (<3>roof.txt) 6 0 R"
                    b" (claim.txt) 7 0 R] >> >> /Collection 9 0 R")),
        (2, pages()),
        (3, page()),
        (5, b"<< /Type /Filespec /F (estimate.txt) /UF (estimate.txt) /EF << /F 14 0 R /UF 14 0 R >> /CI 17 0 R >>"),
        (6, b"<< /Type /Filespec /F (roof.txt) /UF (roof.txt) /EF << /F 15 0 R /UF 15 0 R >> /CI 18 0 R >>"),
        (7, b"<< /Type /Filespec /F (claim.txt) /UF (claim.txt) /EF << /F 16 0 R /UF 16 0 R >> /CI 19 0 R >>"),
        (9, collection),
        (10, b"<< /Type /Folder /ID 0 /Name (Claim 1042) /Free [4 2147483647] /Child 12 0 R >>"),
        (11, b"<< /Type /Folder /ID 1 /Name (Photos) /Parent 10 0 R /Child 13 0 R >>"),
        (12, b"<< /Type /Folder /ID 2 /Name (Estimates) /Parent 10 0 R /Desc (Contractor bids) /Next 11 0 R >>"),
        (13, b"<< /Type /Folder /ID 3 /Name (Exterior) /Parent 11 0 R >>"),
        (14, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain /Params << /Size 18 >>", b"Roof: 12,400 USD.\n")),
        (15, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain /Params << /Size 18 >>", b"Shingles missing.\n")),
        (16, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain /Params << /Size 15 >>", b"Claim 1042 v1.\n")),
        (17, b"<< /Type /CollectionItem /from << /Type /CollectionSubitem /D (Roofer) /P (Bid: ) >>"
             b" /received (D:20240305120000Z) /amount 12400.5 >>"),
        (18, b"<< /Type /CollectionItem /from (Adjuster) /received (D:20240301093000Z) /amount 3 >>"),
        (19, b"<< /Type /CollectionItem /from (Policyholder) >>"),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % ((file_id("collection-folders-nested").hex().encode(),) * 2))


WRAPPER_PAYLOAD_NAME = b"Standard Protected PDF.pdf"


def encrypted_payload(name: str) -> bytes:
    """The encrypted payload of encrypted-wrapper.pdf: two text pages encrypted with the standard security handler
    R6 (V 5, AES-256) and user password "p\u00e4sswort" (7.6.4.4)."""
    key = fixed_bytes(name + ":file-key", 32)
    encrypt = aes256_encryptor(name, key)
    enc = (b"<< /Filter /Standard /V 5 /R 6 /Length 256 " + r6_entries(name, key, USER_PASSWORD_R6, OWNER_PASSWORD, PERMISSIONS)
           + b" /CF << /StdCF << /CFM /AESV3 /AuthEvent /DocOpen /Length 32 >> >> /StmF /StdCF /StrF /StdCF >>")
    id0 = file_id(name)
    f = File("2.0", binary=True)
    f.add(1, catalog())
    f.add(2, pages([3, 5]))
    f.add(3, page(contents=4, font=7))
    f.add(4, stream(b"", encrypt(4, "stream", text_content(b"Payload page 1"))))
    f.add(5, page(contents=6, font=7))
    f.add(6, stream(b"", encrypt(6, "stream", text_content(b"Payload page 2"))))
    f.add(7, HELVETICA)
    f.add(8, enc)
    return f.finish_classic(b"<< /Size 9 /Root 1 0 R /Encrypt 8 0 R /ID [<%s> <%s>] >>" % ((id0.hex().encode(),) * 2))


def gen_encrypted_wrapper() -> bytes:
    """7.6.7 unencrypted wrapper document: an unencrypted PDF 2.0 cover page whose catalog has a Collection with
    D naming the payload and View /H, the payload's file specification as the only EmbeddedFiles entry (7.7.4,
    Table 32) and in the catalog AF array (14.13), AFRelationship /EncryptedPayload (Table 43) and an encrypted
    payload dictionary (Table 28: Type /EncryptedPayload, Subtype /Standard, Version /6). F and UF name the
    cryptographic filter, not the payload's own file name (Table 43). The embedded file stream (7.11.4) is
    Flate-encoded with Subtype application/pdf and Params Size, ModDate and CheckSum."""
    payload = encrypted_payload("encrypted-wrapper:payload")
    id0 = file_id("encrypted-wrapper").hex().encode()
    return simple_file([
        (1, catalog(b" /Names << /EmbeddedFiles << /Names [(%s) 6 0 R] >> >> /AF [6 0 R]"
                    b" /Collection << /Type /Collection /D (%s) /View /H >>" % (WRAPPER_PAYLOAD_NAME, WRAPPER_PAYLOAD_NAME))),
        (2, pages()),
        (3, page(contents=4, font=5)),
        (4, stream(b"", text_content(b"Open with the Standard security handler"))),
        (5, HELVETICA),
        (6, b"<< /Type /Filespec /F (%s) /UF (%s) /Desc (This embedded file is encrypted with the Standard security handler)"
            b" /EF << /F 7 0 R /UF 7 0 R >> /EP << /Type /EncryptedPayload /Subtype /Standard /Version /6 >>"
            b" /AFRelationship /EncryptedPayload >>" % (WRAPPER_PAYLOAD_NAME, WRAPPER_PAYLOAD_NAME)),
        (7, stream(b"/Type /EmbeddedFile /Subtype /application#2Fpdf /Filter /FlateDecode"
                   b" /Params << /Size %d /ModDate (D:20240101000000Z) /CheckSum <%s> >>" % (
                       len(payload), hashlib.md5(payload).hexdigest().encode()), flate(payload))),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def xmp_titled(title: bytes) -> bytes:
    """A minimal XMP packet (14.3.2) whose dc:title is ``title``."""
    return XMP.replace(b">Broadside<", b">" + title + b"<")


def af_filespec(name: bytes, relationship: bytes | None, ef: int | None = None) -> bytes:
    """7.11.3 file specification for an associated file (14.13): embedded when ``ef`` is given, else external."""
    body = b"<< /Type /Filespec /F (%s) /UF (%s)" % (name, name)
    if relationship is not None:
        body += b" /AFRelationship /" + relationship
    if ef is not None:
        body += b" /EF << /F %d 0 R /UF %d 0 R >>" % (ef, ef)
    return body + b" >>"


def gen_associated_files() -> bytes:
    """14.13 associated files at every location: catalog (Source, embedded), page (Data), form XObject
    (Supplement, embedded application/mathml+xml), image XObject (Data), annotation (no AFRelationship:
    Unspecified), structure tree root (Alternative), structure element (Alternative), DPart (Source),
    metadata stream (Schema), marked content /AF /MF1 with an MCAF property list (errata Table 409a) and
    /AF /MF2 with a bare array resource (14.13.5 Example 2). PDF 2.0 with a trailer ID (7.5.5)."""
    id0 = file_id("associated-files").hex().encode()
    content = b"/AF /MF1 BDC 0 0 10 10 re f EMC\n/AF /MF2 BDC /Fm Do EMC\nq 10 0 0 10 20 0 cm /Im Do Q\n"
    return simple_file([
        (1, catalog(b" /AF [20 0 R] /StructTreeRoot 6 0 R /DPartRoot 8 0 R /Metadata 10 0 R /MarkInfo << /Marked true >>")),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /AF [21 0 R] /DPart 9 0 R /Annots [5 0 R] /Resources << /XObject << /Fm 11 0 R /Im 12 0 R >>"
                       b" /Properties << /MF1 13 0 R /MF2 [31 0 R] >> >>")),
        (4, stream(b"", content)),
        (5, b"<< /Type /Annot /Subtype /Square /Rect [100 100 200 200] /AF [22 0 R] >>"),
        (6, b"<< /Type /StructTreeRoot /K 7 0 R /AF [23 0 R] >>"),
        (7, b"<< /Type /StructElem /S /Document /P 6 0 R /AF [24 0 R] >>"),
        (8, b"<< /Type /DPartRoot /DPartRootNode 9 0 R >>"),
        (9, b"<< /Type /DPart /Parent 8 0 R /Start 3 0 R /End 3 0 R /AF [25 0 R] >>"),
        (10, stream(b"/Type /Metadata /Subtype /XML /AF [26 0 R]", XMP)),
        (11, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10] /AF [27 0 R]", b"40 0 10 10 re f")),
        (12, stream(b"/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /AF [28 0 R]", b"\x80")),
        (13, b"<< /MCAF [29 0 R] >>"),
        (20, af_filespec(b"source.txt", b"Source", ef=30)),
        (21, af_filespec(b"page-data.csv", b"Data")),
        (22, af_filespec(b"annotation.txt", None)),
        (23, af_filespec(b"tree.txt", b"Alternative")),
        (24, af_filespec(b"element.txt", b"Alternative")),
        (25, af_filespec(b"part.txt", b"Source")),
        (26, af_filespec(b"schema.xsd", b"Schema")),
        (27, af_filespec(b"equation.mml", b"Supplement", ef=32)),
        (28, af_filespec(b"image-data.csv", b"Data")),
        (29, af_filespec(b"marked.csv", b"Data")),
        (30, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain /Params << /ModDate (D:20240101000000Z) /Size 6 >>", b"source")),
        (31, af_filespec(b"marked-legacy.txt", b"Supplement")),
        (32, stream(b"/Type /EmbeddedFile /Subtype /application#2Fmathml+xml /Params << /ModDate (D:20240101000000Z) >>",
                    b"<math><mi>x</mi></math>")),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


FACTURX_INVOICE = (b'<?xml version="1.0" encoding="UTF-8"?>\n'
                   b'<rsm:CrossIndustryInvoice xmlns:rsm="urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100"'
                   b' xmlns:ram="urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100">\n'
                   b' <rsm:ExchangedDocumentContext><ram:GuidelineSpecifiedDocumentContextParameter>'
                   b'<ram:ID>urn:factur-x.eu:1p0:minimum</ram:ID></ram:GuidelineSpecifiedDocumentContextParameter>'
                   b'</rsm:ExchangedDocumentContext>\n'
                   b' <rsm:ExchangedDocument><ram:ID>INV-42</ram:ID><ram:TypeCode>380</ram:TypeCode></rsm:ExchangedDocument>\n'
                   b'</rsm:CrossIndustryInvoice>\n')

FACTURX_XMP = (b'<?xpacket begin="\xef\xbb\xbf" id="W5M0MpCehiHzreSzNTczkc9d"?>\n'
               b'<x:xmpmeta xmlns:x="adobe:ns:meta/">\n'
               b' <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">\n'
               b'  <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="3" pdfaid:conformance="B"/>\n'
               b'  <rdf:Description rdf:about="" xmlns:fx="urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#">\n'
               b'   <fx:DocumentType>INVOICE</fx:DocumentType>\n'
               b'   <fx:DocumentFileName>factur-x.xml</fx:DocumentFileName>\n'
               b'   <fx:Version>1.0</fx:Version>\n'
               b'   <fx:ConformanceLevel>MINIMUM</fx:ConformanceLevel>\n'
               b'  </rdf:Description>\n'
               b'  <rdf:Description rdf:about="" xmlns:pdfaExtension="http://www.aiim.org/pdfa/ns/extension/"'
               b' xmlns:pdfaSchema="http://www.aiim.org/pdfa/ns/schema#" xmlns:pdfaProperty="http://www.aiim.org/pdfa/ns/property#">\n'
               b'   <pdfaExtension:schemas><rdf:Bag><rdf:li rdf:parseType="Resource">\n'
               b'    <pdfaSchema:schema>Factur-X PDFA Extension Schema</pdfaSchema:schema>\n'
               b'    <pdfaSchema:namespaceURI>urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#</pdfaSchema:namespaceURI>\n'
               b'    <pdfaSchema:prefix>fx</pdfaSchema:prefix>\n'
               b'    <pdfaSchema:property><rdf:Seq>\n'
               + b''.join(b'     <rdf:li rdf:parseType="Resource"><pdfaProperty:name>%s</pdfaProperty:name>'
                          b'<pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category>'
                          b'<pdfaProperty:description>%s</pdfaProperty:description></rdf:li>\n' % pair for pair in [
                              (b"DocumentFileName", b"The name of the embedded XML document"),
                              (b"DocumentType", b"The type of the hybrid document in capital letters, e.g. INVOICE or ORDER"),
                              (b"Version", b"The actual version of the standard applying to the embedded XML document"),
                              (b"ConformanceLevel", b"The conformance level of the embedded XML document")])
               + b'    </rdf:Seq></pdfaSchema:property>\n'
               b'   </rdf:li></rdf:Bag></pdfaExtension:schemas>\n'
               b'  </rdf:Description>\n'
               b' </rdf:RDF>\n'
               b'</x:xmpmeta>\n'
               b'<?xpacket end="w"?>')


def gen_factur_x_minimal() -> bytes:
    """Factur-X 1.0 / ZUGFeRD 2.x hybrid invoice, MINIMUM profile: a CII XML file (text/xml, Params ModDate and Size) listed
    in EmbeddedFiles (7.7.4, 7.11.4) and in the catalog AF with AFRelationship /Data (14.13.3), and a catalog XMP packet
    (14.3.2) with the fx properties and the PDF/A extension schema describing them (ISO 19005-3 6.6). Not a complete
    PDF/A-3 file (no output intent): a fixture for reading the invoice back."""
    return simple_file([
        (1, catalog(b" /Metadata 4 0 R /Names << /EmbeddedFiles 5 0 R >> /AF [6 0 R]")),
        (2, pages()),
        (3, page()),
        (4, stream(b"/Type /Metadata /Subtype /XML", FACTURX_XMP)),
        (5, b"<< /Names [(factur-x.xml) 6 0 R] >>"),
        (6, b"<< /Type /Filespec /F (factur-x.xml) /UF (factur-x.xml) /Desc (Factur-X invoice) /AFRelationship /Data"
            b" /EF << /F 7 0 R /UF 7 0 R >> >>"),
        (7, stream(b"/Type /EmbeddedFile /Subtype /text#2Fxml /Params << /Size %d /ModDate (D:20260102030405Z) >>"
                   % len(FACTURX_INVOICE), FACTURX_INVOICE)),
    ], version="1.7")


def gen_object_metadata() -> bytes:
    """14.3.2 and PDF 2.0 Application Note 003: a Metadata stream, each with a distinct dc:title, on the catalog
    (Document), a page, an image XObject, a form XObject, an ICCBased colour space stream, an embedded TrueType
    font program (FontFile2), a tiling pattern, a shading dictionary, a marked-content property list, an
    optional content group, an annotation and an embedded file stream."""
    font, widths = minimal_truetype()
    first, last = min(widths), max(widths)
    w = b" ".join(b"%d" % widths[c] for c in range(first, last + 1))
    titles = [b"Document", b"Page", b"Image", b"Form", b"ICC profile", b"Font program", b"Tiling pattern",
              b"Shading", b"Marked content", b"Optional content", b"Annotation", b"Embedded file"]
    meta = {title: 40 + i for i, title in enumerate(titles)}
    objects = [
        (1, catalog(b" /Metadata %d 0 R /OCProperties << /OCGs [15 0 R] /D << >> >>"
                    b" /Names << /EmbeddedFiles << /Names [(attached.txt) 16 0 R] >> >>" % meta[b"Document"])),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /Metadata %d 0 R /Annots [14 0 R] /Resources << /XObject << /Im 5 0 R /Fm 6 0 R >>"
                       b" /ColorSpace << /CS0 [/ICCBased 7 0 R] >> /Font << /F1 8 0 R >> /Pattern << /P0 10 0 R >>"
                       b" /Shading << /Sh0 11 0 R >> /Properties << /MC0 12 0 R /OC0 15 0 R >> >>" % meta[b"Page"])),
        (4, stream(b"", b"/Im Do /Fm Do /Span /MC0 BDC EMC /OC /OC0 BDC EMC BT /F1 24 Tf 72 700 Td (HI) Tj ET\n")),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Metadata %d 0 R"
                   % meta[b"Image"], b"\x80")),
        (6, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Metadata %d 0 R" % meta[b"Form"], b"0 0 10 10 re f")),
        (7, stream(b"/N 1 /Alternate /DeviceGray /Metadata %d 0 R" % meta[b"ICC profile"], b"ICC")),
        (8, b"<< /Type /Font /Subtype /TrueType /BaseFont /BroadsideMinimal /FirstChar %d /LastChar %d "
            b"/Widths [%s] /Encoding /WinAnsiEncoding /FontDescriptor 9 0 R >>" % (first, last, w)),
        (9, b"<< /Type /FontDescriptor /FontName /BroadsideMinimal /Flags 32 /FontBBox [0 0 700 700] "
            b"/ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile2 13 0 R >>"),
        (10, stream(b"/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10"
                    b" /Resources << >> /Metadata %d 0 R" % meta[b"Tiling pattern"], b"0 0 5 5 re f")),
        (11, b"<< /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 0] /Function << /FunctionType 2 /Domain [0 1]"
             b" /C0 [0] /C1 [1] /N 1 >> /Metadata %d 0 R >>" % meta[b"Shading"]),
        (12, b"<< /Metadata %d 0 R >>" % meta[b"Marked content"]),
        (13, stream(b"/Length1 %d /Metadata %d 0 R" % (len(font), meta[b"Font program"]), font)),
        (14, b"<< /Type /Annot /Subtype /Square /Rect [100 100 200 200] /Metadata %d 0 R >>" % meta[b"Annotation"]),
        (15, b"<< /Type /OCG /Name (Layer) /Metadata %d 0 R >>" % meta[b"Optional content"]),
        (16, b"<< /Type /Filespec /F (attached.txt) /UF (attached.txt) /EF << /F 17 0 R /UF 17 0 R >> >>"),
        (17, stream(b"/Type /EmbeddedFile /Subtype /text#2Fplain /Metadata %d 0 R" % meta[b"Embedded file"], b"attached")),
    ]
    objects += [(meta[title], stream(b"/Type /Metadata /Subtype /XML", xmp_titled(title))) for title in titles]
    return simple_file(objects, binary=True)


def declarations_xmp(namespace: bytes, body: bytes) -> bytes:
    """An XMP packet (ISO 16684-1) holding a pdfd:declarations bag (PDF Declarations 7.1, 8.1)."""
    return (b'<?xpacket begin="\xef\xbb\xbf" id="W5M0MpCehiHzreSzNTczkc9d"?>\n'
            b'<x:xmpmeta xmlns:x="adobe:ns:meta/">\n'
            b' <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">\n'
            b'  <rdf:Description rdf:about="" xmlns:pdfd="' + namespace + b'">\n'
            b'   <pdfd:declarations><rdf:Bag>\n' + body +
            b'   </rdf:Bag></pdfd:declarations>\n'
            b'  </rdf:Description>\n'
            b' </rdf:RDF>\n'
            b'</x:xmpmeta>\n'
            b'<?xpacket end="w"?>')


def gen_declarations() -> bytes:
    """PDF Declarations 7-8: the catalog XMP holds two declarations, ISO/TS 32005 with one claim (claimBy,
    claimDate, claimCredentials, claimReport as an Annex O #ef= fragment) written with rdf:parseType="Resource",
    and WTPDF reuse written as a nested rdf:Description with white space around the URI; the page XMP holds one
    object-level declaration under the https namespace TS 32005 Table 1 shows. PDF 2.0 with a trailer ID."""
    id0 = file_id("declarations").hex().encode()
    document = declarations_xmp(b"http://pdfa.org/declarations/",
        b'    <rdf:li rdf:parseType="Resource">\n'
        b'     <pdfd:conformsTo>https://pdfa.org/declarations#iso32005</pdfd:conformsTo>\n'
        b'     <pdfd:claimData><rdf:Bag><rdf:li rdf:parseType="Resource">\n'
        b'      <pdfd:claimBy>Broadside corpus</pdfd:claimBy>\n'
        b'      <pdfd:claimDate>2024-05-06</pdfd:claimDate>\n'
        b'      <pdfd:claimCredentials>Generated by generate.py</pdfd:claimCredentials>\n'
        b'      <pdfd:claimReport>#ef=report.html</pdfd:claimReport>\n'
        b'     </rdf:li></rdf:Bag></pdfd:claimData>\n'
        b'    </rdf:li>\n'
        b'    <rdf:li><rdf:Description>\n'
        b'     <pdfd:conformsTo>\n       http://pdfa.org/declarations/wtpdf/#reuse1.0\n     </pdfd:conformsTo>\n'
        b'    </rdf:Description></rdf:li>\n')
    page_xmp = declarations_xmp(b"https://pdfa.org/declarations/",
        b'    <rdf:li rdf:parseType="Resource"><pdfd:conformsTo>http://pdfa.org/declarations/wtpdf/#accessibility1.0</pdfd:conformsTo></rdf:li>\n')
    return simple_file([
        (1, catalog(b" /Metadata 4 0 R")),
        (2, pages()),
        (3, page(extra=b" /Metadata 5 0 R")),
        (4, stream(b"/Type /Metadata /Subtype /XML", document)),
        (5, stream(b"/Type /Metadata /Subtype /XML", page_xmp)),
    ], version="2.0", binary=True, trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_tagged_structure() -> bytes:
    """14.6 marked content, 14.7 logical structure and 14.8 tagged PDF: a heading, a paragraph with a
    Link annotation (OBJR, StructParent), a two-item list and a two-by-two table, all as MCIDs 0..9 on
    one page (StructParents 0), plus a pagination artifact outside the tree. ParentTree (14.7.5.4),
    IDTree, RoleMap (Para -> P in the default 1.7 namespace), ClassMap with C and A on the heading
    (14.7.6.2: A wins), namespaces (14.7.4) PDF 2.0 and a custom one whose RoleMapNS maps Chapter to
    [/Sect <2.0>] (14.8.6.2), and one marked-content reference dictionary (Table 357) for MCID 9. The content
    paints the table before the heading, so page content order differs from logical content order (14.8.2.5)."""
    content = b"\n".join([
        b"/Artifact <</Type /Pagination /Subtype /PageNum>> BDC BT /F1 10 Tf 300 40 Td (1) Tj ET EMC",
        b"/TH <</MCID 6>> BDC BT /F1 12 Tf 72 610 Td (Name) Tj ET EMC",
        b"/TH <</MCID 7>> BDC BT /F1 12 Tf 200 610 Td (Value) Tj ET EMC",
        b"/TD <</MCID 8>> BDC BT /F1 12 Tf 72 595 Td (Alpha) Tj ET EMC",
        b"/TD <</MCID 9>> BDC BT /F1 12 Tf 200 595 Td (1) Tj ET EMC",
        b"/H1 <</MCID 0>> BDC BT /F1 24 Tf 72 720 Td (Broadside) Tj ET EMC",
        b"/P <</MCID 1>> BDC BT /F1 12 Tf 72 690 Td (A paragraph with a link.) Tj ET EMC",
        b"/Lbl <</MCID 2>> BDC BT /F1 12 Tf 72 660 Td (1.) Tj ET EMC",
        b"/LBody <</MCID 3>> BDC BT /F1 12 Tf 96 660 Td (First item) Tj ET EMC",
        b"/Lbl <</MCID 4>> BDC BT /F1 12 Tf 72 645 Td (2.) Tj ET EMC",
        b"/LBody <</MCID 5>> BDC BT /F1 12 Tf 96 645 Td (Second item) Tj ET EMC",
    ])
    ns20 = b"/NS 7 0 R"
    id0 = file_id("tagged-structure").hex().encode()

    def elem(s: bytes, parent: int, extra: bytes) -> bytes:
        return b"<< /Type /StructElem /S /%s /P %d 0 R %s >>" % (s, parent, extra)

    return simple_file([
        (1, catalog(b" /MarkInfo << /Marked true >> /StructTreeRoot 10 0 R /Lang (en-US)")),
        (2, pages()),
        (3, page(contents=4, font=6, extra=b" /StructParents 0 /Tabs /S /Annots [5 0 R]")),
        (4, stream(b"", content)),
        (5, b"<< /Type /Annot /Subtype /Link /Rect [72 686 240 702] /Border [0 0 0] "
            b"/A << /S /URI /URI (https://example.com/) >> /StructParent 1 >>"),
        (6, HELVETICA),
        (7, b"<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>"),
        (8, b"<< /Type /Namespace /NS (https://example.com/broadside-corpus) /RoleMapNS << /Chapter [/Sect 7 0 R] >> >>"),
        (10, b"<< /Type /StructTreeRoot /K [11 0 R] "
             b"/ParentTree << /Nums [0 [13 0 R 14 0 R 17 0 R 18 0 R 20 0 R 21 0 R 24 0 R 25 0 R 27 0 R 28 0 R] 1 14 0 R] >> "
             b"/ParentTreeNextKey 2 /IDTree << /Names [(h1) 24 0 R (tbl1) 22 0 R] >> /RoleMap << /Para /P >> "
             b"/ClassMap << /Centered << /O /Layout /TextAlign /Center /SpaceAfter 6 >> >> /Namespaces [7 0 R 8 0 R] >>"),
        (11, elem(b"Document", 10, ns20 + b" /K [12 0 R]")),
        (12, elem(b"Chapter", 11, b"/NS 8 0 R /T (Chapter 1) /K [13 0 R 14 0 R 15 0 R 22 0 R]")),
        (13, elem(b"H1", 12, ns20 + b" /Pg 3 0 R /K 0 /C /Centered /A << /O /Layout /SpaceAfter 12 >>")),
        (14, elem(b"Para", 12, b"/Pg 3 0 R /K [1 << /Type /OBJR /Obj 5 0 R >>] /A << /O /Layout /TextAlign /Justify >>")),
        (15, elem(b"L", 12, ns20 + b" /A << /O /List /ListNumbering /Decimal >> /K [16 0 R 19 0 R]")),
        (16, elem(b"LI", 15, ns20 + b" /K [17 0 R 18 0 R]")),
        (17, elem(b"Lbl", 16, ns20 + b" /Pg 3 0 R /K 2")),
        (18, elem(b"LBody", 16, ns20 + b" /Pg 3 0 R /K 3")),
        (19, elem(b"LI", 15, ns20 + b" /K [20 0 R 21 0 R]")),
        (20, elem(b"Lbl", 19, ns20 + b" /Pg 3 0 R /K 4")),
        (21, elem(b"LBody", 19, ns20 + b" /Pg 3 0 R /K 5")),
        (22, elem(b"Table", 12, ns20 + b" /ID (tbl1) /A << /O /Table /Summary (Names and values) >> /K [23 0 R 26 0 R]")),
        (23, elem(b"TR", 22, ns20 + b" /K [24 0 R 25 0 R]")),
        (24, elem(b"TH", 23, ns20 + b" /ID (h1) /Pg 3 0 R /K 6 /A [<< /O /Table /Scope /Column >> 0]")),
        (25, elem(b"TH", 23, ns20 + b" /Pg 3 0 R /K 7")),
        (26, elem(b"TR", 22, ns20 + b" /K [27 0 R 28 0 R]")),
        (27, elem(b"TD", 26, ns20 + b" /Pg 3 0 R /K 8 /A << /O /Table /Headers [(h1)] >>")),
        (28, elem(b"TD", 26, ns20 + b" /K << /Type /MCR /MCID 9 /Pg 3 0 R >>")),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_layout_tagged() -> bytes:
    """14.8.4 standard structure types read as a layout tree (ISO/TS 32005): a PDF 2.0 tagged page (/StructParents 0)
    whose Document > Sect holds an H (level from nesting, 14.8.4.5 Table 366), a role-mapped Para (RoleMap /Para /P)
    with a Link (MCID and an OBJR to a Link annotation, /StructParent 1) inside its text, an FENote, a Figure with
    /Alt over an image XObject and a Caption, a Formula with /Alt over an empty sequence and a Layout BBox attribute
    (14.8.5.4.3), a Table whose THead holds TH cells with RowSpan 2 and ColSpan 2 and whose TBody TD cells name their
    headers by ID (Table 384 Headers, IDTree), one TD empty, a NonStruct around a P (14.8.4.4), and an Artifact element
    (14.8.4.8.7). The content paints the table first."""
    content = b"\n".join([
        b"/TH <</MCID 8>> BDC BT /F1 12 Tf 72 500 Td (Name) Tj ET EMC",
        b"/TH <</MCID 9>> BDC BT /F1 12 Tf 200 500 Td (First half) Tj ET EMC",
        b"/TH <</MCID 10>> BDC BT /F1 12 Tf 200 485 Td (Q1) Tj ET EMC",
        b"/TH <</MCID 11>> BDC BT /F1 12 Tf 300 485 Td (Q2) Tj ET EMC",
        b"/TD <</MCID 12>> BDC BT /F1 12 Tf 72 470 Td (Alpha) Tj ET EMC",
        b"/TD <</MCID 13>> BDC BT /F1 12 Tf 200 470 Td (1) Tj ET EMC",
        b"/TD <</MCID 14>> BDC BT /F1 12 Tf 300 470 Td (2) Tj ET EMC",
        b"/TD <</MCID 15>> BDC BT /F1 12 Tf 72 455 Td (Beta) Tj ET EMC",
        b"/TD <</MCID 16>> BDC BT /F1 12 Tf 300 455 Td (4) Tj ET EMC",
        b"/H <</MCID 0>> BDC BT /F1 18 Tf 72 720 Td (Results) Tj ET EMC",
        b"/P <</MCID 1>> BDC BT /F1 12 Tf 72 696 Td (See the ) Tj ET EMC",
        b"/Link <</MCID 2>> BDC BT /F1 12 Tf 116.7 696 Td (report) Tj ET EMC",
        b"/P <</MCID 3>> BDC BT /F1 12 Tf 148.044 696 Td (.) Tj ET EMC",
        b"/FENote <</MCID 4>> BDC BT /F1 9 Tf 72 60 Td (1 Fetched in 2026.) Tj ET EMC",
        b"/Figure <</MCID 5>> BDC q 100 0 0 100 72 580 cm /Im1 Do Q EMC",
        b"/Caption <</MCID 6>> BDC BT /F1 10 Tf 72 565 Td (Figure 1. A grey square) Tj ET EMC",
        b"/Formula <</MCID 7>> BDC EMC",
        b"/P <</MCID 17>> BDC BT /F1 12 Tf 72 420 Td (Grouped without structure.) Tj ET EMC",
        b"/Span <</MCID 18>> BDC BT /F1 10 Tf 500 750 Td (Draft) Tj ET EMC",
    ])
    ns = b"/NS 7 0 R"
    id0 = file_id("layout-tagged").hex().encode()

    def elem(s: bytes, parent: int, extra: bytes) -> bytes:
        return b"<< /Type /StructElem /S /%s /P %d 0 R %s %s >>" % (s, parent, ns if s != b"Para" else b"", extra)

    pg = b"/Pg 3 0 R"
    # MCID -> owning element, for the parent tree (14.7.5.4).
    owners = {0: 13, 1: 14, 2: 15, 3: 14, 4: 16, 5: 17, 6: 18, 7: 19, 8: 23, 9: 24, 10: 26, 11: 27,
              12: 30, 13: 31, 14: 32, 15: 34, 16: 36, 17: 38, 18: 39}
    parent_array = b" ".join(b"%d 0 R" % owners[m] for m in range(19))
    return simple_file([
        (1, catalog(b" /MarkInfo << /Marked true >> /StructTreeRoot 10 0 R /Lang (en-US)")),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << /Font << /F1 6 0 R >> /XObject << /Im1 8 0 R >> >> /StructParents 0 /Tabs /S /Annots [5 0 R]")),
        (4, stream(b"", content)),
        (5, b"<< /Type /Annot /Subtype /Link /Rect [116 692 148 708] /Border [0 0 0] "
            b"/A << /S /URI /URI (https://example.com/report) >> /StructParent 1 >>"),
        (6, HELVETICA),
        (7, b"<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>"),
        (8, stream(b"/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", b"\x80")),
        (10, b"<< /Type /StructTreeRoot /K [11 0 R] /ParentTree << /Nums [0 [%s] 1 15 0 R] >> /ParentTreeNextKey 2 "
             b"/IDTree << /Names [(half) 24 0 R (q1) 26 0 R (q2) 27 0 R] >> /RoleMap << /Para /P >> /Namespaces [7 0 R] >>"
             % parent_array),
        (11, elem(b"Document", 10, b"/K [12 0 R]")),
        (12, elem(b"Sect", 11, b"/K [13 0 R 14 0 R 16 0 R 17 0 R 19 0 R 20 0 R 37 0 R 39 0 R]")),
        (13, elem(b"H", 12, pg + b" /K 0")),
        (14, elem(b"Para", 12, pg + b" /K [1 15 0 R 3]")),
        (15, elem(b"Link", 14, pg + b" /K [2 << /Type /OBJR /Obj 5 0 R >>]")),
        (16, elem(b"FENote", 12, pg + b" /K 4")),
        (17, elem(b"Figure", 12, pg + b" /Alt (A grey square) /K [5 18 0 R]")),
        (18, elem(b"Caption", 17, pg + b" /K 6")),
        (19, elem(b"Formula", 12, pg + b" /Alt (E = mc2) /A << /O /Layout /BBox [200 580 300 620] >> /K 7")),
        (20, elem(b"Table", 12, b"/K [21 0 R 28 0 R]")),
        (21, elem(b"THead", 20, b"/K [22 0 R 25 0 R]")),
        (22, elem(b"TR", 21, b"/K [23 0 R 24 0 R]")),
        (23, elem(b"TH", 22, pg + b" /K 8 /A << /O /Table /RowSpan 2 >>")),
        (24, elem(b"TH", 22, pg + b" /ID (half) /K 9 /A << /O /Table /ColSpan 2 /Scope /Column >>")),
        (25, elem(b"TR", 21, b"/K [26 0 R 27 0 R]")),
        (26, elem(b"TH", 25, pg + b" /ID (q1) /K 10")),
        (27, elem(b"TH", 25, pg + b" /ID (q2) /K 11")),
        (28, elem(b"TBody", 20, b"/K [29 0 R 33 0 R]")),
        (29, elem(b"TR", 28, b"/K [30 0 R 31 0 R 32 0 R]")),
        (30, elem(b"TD", 29, pg + b" /K 12")),
        (31, elem(b"TD", 29, pg + b" /K 13 /A << /O /Table /Headers [(q1) (half)] >>")),
        (32, elem(b"TD", 29, pg + b" /K 14 /A << /O /Table /Headers [(q2) (half)] >>")),
        (33, elem(b"TR", 28, b"/K [34 0 R 35 0 R 36 0 R]")),
        (34, elem(b"TD", 33, pg + b" /K 15")),
        (35, elem(b"TD", 33, b"")),
        (36, elem(b"TD", 33, pg + b" /K 16 /A << /O /Table /Headers [(q2)] >>")),
        (37, elem(b"NonStruct", 12, b"/K [38 0 R]")),
        (38, elem(b"P", 37, pg + b" /K 17")),
        (39, elem(b"Artifact", 12, pg + b" /K 18")),
    ], version="2.0", binary=True, trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


TWO_COLUMN_PARAGRAPHS = [
    # (column x, first baseline, first-line indent, lines); the left column's paragraphs follow each other, the right
    # column's second paragraph is set off by extra space instead of an indent.
    (72, 700, 12, [b"Columns are found from the white", b"space that runs down the page", b"between blocks of text, and the",
                   b"reader goes down one column first."]),
    (72, 652, 12, [b"A paragraph starts where a line", b"is indented from the left edge", b"of its column."]),
    (324, 700, 12, [b"The second column is read after", b"the first one, even when the", b"content stream draws the lines",
                    b"across both columns in turn."]),
    (324, 642, 0, [b"Extra space between lines also", b"starts a new paragraph here."]),
]


def two_column_lines() -> list[tuple[int, int, int, bytes]]:
    """The two-column page's lines as (paragraph, x, baseline, text), in the order the content draws them: row by row
    across both columns, top to bottom, so content order is not reading order."""
    lines = []
    for index, (x, y, indent, texts) in enumerate(TWO_COLUMN_PARAGRAPHS):
        for row, text in enumerate(texts):
            lines.append((index, x + (indent if row == 0 else 0), y - 12 * row, text))
    return sorted(lines, key=lambda line: (-line[2], line[1]))


def gen_layout_two_column_untagged() -> bytes:
    """Layout detection (spec story 36) over an untagged page: two columns of Helvetica 10 on a 12-point pitch, four
    paragraphs (three start with a 12-point first-line indent, one after 10 points of extra space). The content draws
    the lines row by row across both columns, so reading order differs from content order. The tagged twin is
    layout-two-column-tagged.pdf."""
    content = b"\n".join(b"BT /F1 10 Tf %d %d Td (%s) Tj ET" % (x, y, text) for _, x, y, text in two_column_lines())
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, font=5)),
        (4, stream(b"", content)),
        (5, HELVETICA),
    ])


def gen_layout_two_column_tagged() -> bytes:
    """14.7.5.2 marked content and 14.8.4.3 P elements over the same page as layout-two-column-untagged.pdf: a PDF 2.0
    tagged file whose Document holds one P per paragraph in reading order, each P over the MCIDs of its lines (the
    content draws them row by row across both columns, so every P has several MCIDs)."""
    lines = two_column_lines()
    content = b"\n".join(b"/P <</MCID %d>> BDC BT /F1 10 Tf %d %d Td (%s) Tj ET EMC" % (mcid, x, y, text)
                         for mcid, (_, x, y, text) in enumerate(lines))
    count = len(TWO_COLUMN_PARAGRAPHS)
    first = 12
    elements = []
    for index in range(count):
        mcids = b" ".join(b"%d" % mcid for mcid, line in enumerate(lines) if line[0] == index)
        elements.append((first + index, b"<< /Type /StructElem /S /P /P 11 0 R /NS 9 0 R /Pg 3 0 R /K [%s] >>" % mcids))
    parents = b" ".join(b"%d 0 R" % (first + line[0]) for line in lines)
    kids = b" ".join(b"%d 0 R" % (first + index) for index in range(count))
    id0 = file_id("layout-two-column-tagged").hex().encode()
    return simple_file([
        (1, catalog(b" /MarkInfo << /Marked true >> /StructTreeRoot 10 0 R /Lang (en-US)")),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Font << /F1 5 0 R >> >> /StructParents 0")),
        (4, stream(b"", content)),
        (5, HELVETICA),
        (9, b"<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>"),
        (10, b"<< /Type /StructTreeRoot /K [11 0 R] /Namespaces [9 0 R] /ParentTree << /Nums [0 [%s]] >> "
             b"/ParentTreeNextKey 1 >>" % parents),
        (11, b"<< /Type /StructElem /S /Document /P 10 0 R /NS 9 0 R /K [%s] >>" % kids),
        *elements,
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


def gen_layout_three_column() -> bytes:
    """Layout detection (spec story 36) over three untagged pages of three columns (Helvetica 9 on an 11-point pitch, two
    paragraphs per column, each with a 9-point first-line indent), under a running header ("Broadside Quarterly" left,
    "Issue 7" right) and a footer ("Page n") repeated on every page. Page 1 has a full-width 18-point title above the
    columns, drawn last; every page draws its columns middle, right, left."""
    names = [b"one", b"two", b"three"]
    objects = [(1, catalog()), (2, pages([3, 5, 7])), (9, HELVETICA)]
    for number in range(1, 4):
        parts = [b"BT /F1 9 Tf 72 750 Td (Broadside Quarterly) Tj ET", b"BT /F1 9 Tf 504 750 Td (Issue 7) Tj ET"]
        for column in (1, 2, 0):
            x = 72 + 180 * column
            paragraphs = [
                [b"Column %s opens page %d with" % (names[column], number), b"a first paragraph of three",
                 b"short lines."],
                [b"Its second paragraph follows", b"right after the first one", b"and closes the column."],
            ]
            y = 660
            for lines in paragraphs:
                for row, text in enumerate(lines):
                    parts.append(b"BT /F1 9 Tf %d %d Td (%s) Tj ET" % (x + (9 if row == 0 else 0), y, text))
                    y -= 11
        parts.append(b"BT /F1 9 Tf 288 40 Td (Page %d) Tj ET" % number)
        if number == 1:
            parts.append(b"BT /F1 18 Tf 72 700 Td (Three Columns Under One Title) Tj ET")
        page_number = 1 + 2 * number
        objects.append((page_number, page(contents=page_number + 1, font=9)))
        objects.append((page_number + 1, stream(b"", b"\n".join(parts))))
    return simple_file(sorted(objects))


def gen_layout_headings_lists() -> bytes:
    """Heading and list detection (spec story 36, issue #188) over one untagged page: body text in Helvetica 10 on a 12-point
    pitch, headings in Helvetica-Bold 20, 14 and 11 (levels 1, 2 and 3), a three-level list (WinAnsi bullets, then a) b) c)
    letters, then i. ii. roman numerals) with a hanging indent under the first item's wrapped line, a decimal list, an
    upper-case roman list whose bodies sit past a gap wider than a column gutter, and an upper-case lettered list in
    parentheses. 9.6.2.2 Standard Type 1 fonts, D.2 WinAnsiEncoding (bullet 0x95)."""
    rows = [
        (2, 20, 72, 740, b"Headings and Lists"),
        (1, 10, 72, 710, b"This page tests the detection of headings and lists from the"),
        (1, 10, 72, 698, b"geometry of untagged text: font size, weight and spacing set"),
        (1, 10, 72, 686, b"headings apart, and markers start list items."),
        (2, 14, 72, 656, b"1 Bulleted items"),
        (1, 10, 72, 632, b"A bulleted list follows, three levels deep, with a hanging"),
        (1, 10, 72, 620, b"indent for the line that wraps."),
        (2, 11, 72, 596, b"1.1 Three levels"),
        (1, 10, 84, 576, b"\x95"), (1, 10, 96, 576, b"The first item has a body long enough to wrap onto"),
        (1, 10, 96, 564, b"a second line under its own text."),
        (1, 10, 84, 552, b"\x95"), (1, 10, 96, 552, b"The second item holds a nested list:"),
        (1, 10, 108, 540, b"a)"), (1, 10, 122, 540, b"a lettered item at the second level"),
        (1, 10, 108, 528, b"b)"), (1, 10, 122, 528, b"another lettered item, which nests deeper:"),
        (1, 10, 134, 516, b"i."), (1, 10, 148, 516, b"a roman item at the third level"),
        (1, 10, 134, 504, b"ii."), (1, 10, 148, 504, b"and a second roman item"),
        (1, 10, 108, 492, b"c)"), (1, 10, 122, 492, b"a third lettered item"),
        (1, 10, 84, 480, b"\x95"), (1, 10, 96, 480, b"The third item closes the list."),
        (2, 14, 72, 450, b"2 Numbered items"),
        (1, 10, 72, 426, b"Numbers, upper-case roman numerals and letters mark ordered lists."),
        (1, 10, 84, 402, b"1."), (1, 10, 100, 402, b"Decimal numbers with a full stop"),
        (1, 10, 84, 390, b"2."), (1, 10, 100, 390, b"count the items of a list"),
        (1, 10, 84, 378, b"3."), (1, 10, 100, 378, b"one after the other."),
        (1, 10, 72, 354, b"Upper-case roman numerals with a wide gap after the marker:"),
        (1, 10, 84, 330, b"I."), (1, 10, 120, 330, b"the first numeral"),
        (1, 10, 84, 318, b"II."), (1, 10, 120, 318, b"the second numeral"),
        (1, 10, 84, 306, b"III."), (1, 10, 120, 306, b"the third numeral"),
        (1, 10, 84, 294, b"IV."), (1, 10, 120, 294, b"the fourth numeral"),
        (1, 10, 72, 270, b"Upper-case letters in parentheses:"),
        (1, 10, 84, 246, b"(A)"), (1, 10, 104, 246, b"a first lettered item"),
        (1, 10, 84, 234, b"(B)"), (1, 10, 104, 234, b"a second lettered item"),
        (1, 10, 84, 222, b"(C)"), (1, 10, 104, 222, b"a third lettered item"),
        (2, 11, 72, 198, b"2.1 Closing"),
        (1, 10, 72, 174, b"A last paragraph ends the page after the lists, back on the"),
        (1, 10, 72, 162, b"left margin of the body text."),
    ]
    content = b"\n".join(b"BT /F%d %d Tf %d %d Td (%s) Tj ET" % (font, size, x, y, text.replace(b"(", b"\\(").replace(b")", b"\\)"))
                          for font, size, x, y, text in rows)
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Font << /F1 5 0 R /F2 6 0 R >> >>")),
        (4, stream(b"", content)),
        (5, HELVETICA),
        (6, b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
    ])


def gen_layout_tables() -> bytes:
    """Table detection (spec story 36, issue #189) over three untagged pages in Helvetica 10 (headers in Helvetica-Bold). Page 1: a
    ruled table whose lines (8.5.2 m/l, 8.5.3.2 S) leave out the sides inside merged cells (a two-row header: Region and Product each
    span two rows, Sales spans two columns over Q1 and Q2; North spans two body rows; Total spans two columns), a paragraph, then an
    unruled table aligned by white space with a bold header row under a heading (Temperature) centred over two columns, and a closing
    paragraph. Pages 2 and 3: a ruled three-column table with a bold header row that runs to the foot of page 2 and continues at the
    top of page 3 without repeating its header. 9.6.2.2 Standard Type 1 fonts."""
    def text(font, x, y, value):
        return b"BT /F%d 10 Tf %d %d Td (%s) Tj ET" % (font, x, y, value)

    def line(x1, y1, x2, y2):
        return b"%d %d m %d %d l S" % (x1, y1, x2, y2)

    page1 = [b"BT /F2 16 Tf 72 740 Td (Detected Tables) Tj ET",
             text(1, 72, 712, b"This page tests table detection from ruling lines and from"),
             text(1, 72, 700, b"aligned white space, with merged cells and header rows."),
             b"0.5 w"]
    page1 += [line(72, 680, 432, 680), line(272, 662, 432, 662), line(72, 644, 432, 644), line(172, 626, 432, 626),
              line(72, 608, 432, 608), line(72, 590, 432, 590), line(72, 572, 432, 572),
              line(72, 680, 72, 572), line(172, 680, 172, 590), line(272, 680, 272, 572), line(352, 662, 352, 572),
              line(432, 680, 432, 572)]
    page1 += [text(2, 77, 658, b"Region"), text(2, 177, 658, b"Product"), text(2, 277, 667, b"Sales"),
              text(2, 277, 649, b"Q1"), text(2, 357, 649, b"Q2"),
              text(1, 77, 622, b"North"), text(1, 177, 631, b"Apples"), text(1, 277, 631, b"120"), text(1, 357, 631, b"135"),
              text(1, 177, 613, b"Pears"), text(1, 277, 613, b"80"), text(1, 357, 613, b"95"),
              text(1, 77, 595, b"South"), text(1, 177, 595, b"Apples"), text(1, 277, 595, b"150"), text(1, 357, 595, b"160"),
              text(1, 77, 577, b"Total"), text(1, 277, 577, b"350"), text(1, 357, 577, b"390")]
    page1 += [text(1, 72, 548, b"Between the tables, a paragraph of running text that is not part"),
              text(1, 72, 536, b"of either table.")]
    page1 += [text(2, 200, 500, b"Temperature"),
              text(2, 72, 486, b"City"), text(2, 200, 486, b"Min"), text(2, 250, 486, b"Max"), text(2, 300, 486, b"Rain")]
    for row, (city, low, high, rain) in enumerate([(b"Oslo", b"-4", b"3", b"49"), (b"Lima", b"15", b"22", b"1"),
                                                   (b"Cairo", b"14", b"25", b"5"), (b"Perth", b"9", b"18", b"146")]):
        y = 472 - 14 * row
        page1 += [text(1, 72, y, city), text(1, 200, y, low), text(1, 250, y, high), text(1, 300, y, rain)]
    page1 += [text(1, 72, 400, b"A closing paragraph follows the unruled table.")]

    def ruled(top, rows, header):
        """A ruled Item/Qty/Price table: one row per entry, 18 points each, from top down."""
        content = [b"0.5 w"]
        bottom = top - 18 * len(rows)
        for index in range(len(rows) + 1):
            content.append(line(72, top - 18 * index, 452, top - 18 * index))
        for x in (72, 252, 352, 452):
            content.append(line(x, top, x, bottom))
        for index, cells in enumerate(rows):
            font = 2 if header and index == 0 else 1
            for x, value in zip((77, 257, 357), cells):
                content.append(text(font, x, top - 18 * index - 13, value))
        return content

    parts = [(b"Part %02d" % n, b"%d" % (n * 3), b"%d.%02d" % divmod(n * 125, 100)) for n in range(1, 17)]
    page2 = [b"BT /F2 16 Tf 72 740 Td (Continued Table) Tj ET",
             text(1, 72, 712, b"The table below runs to the foot of the page and goes on at the"),
             text(1, 72, 700, b"top of the next one.")]
    page2 += ruled(300, [(b"Item", b"Qty", b"Price")] + parts[:11], header=True)
    page3 = ruled(740, parts[11:], header=False)
    page3 += [text(1, 72, 620, b"The table above continues the one on the previous page.")]
    fonts = b" /Resources << /Font << /F1 5 0 R /F2 6 0 R >> >>"
    return simple_file([
        (1, catalog()),
        (2, pages([3, 7, 9])),
        (3, page(contents=4, resources=False, extra=fonts)),
        (4, stream(b"", b"\n".join(page1))),
        (5, HELVETICA),
        (6, b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
        (7, page(contents=8, resources=False, extra=fonts)),
        (8, stream(b"", b"\n".join(page2))),
        (9, page(contents=10, resources=False, extra=fonts)),
        (10, stream(b"", b"\n".join(page3))),
    ])


def gen_layout_type3_shows() -> bytes:
    """Auto-tagging a Type 3 show sequence (issue #748): an untagged page whose one text object (9.4.1) shows (AA) with Tj
    and then [(A) -250 (A)] with TJ (9.4.3, Table 107) in a Type 3 font (9.6.4, Tables 110, 111) at 24 pt from (72, 700).
    Glyph A is a 750-unit square declared with d1 (FontMatrix 0.001, width 750); a ToUnicode CMap (9.10.3) maps code 65
    to U+0041. Every shown glyph runs a glyph description, so a tagging walk that loses its place after the first one
    leaves the TJ outside any marked-content sequence (14.6, 14.8.2)."""
    content = b"BT /T3 24 Tf 72 700 Td (AA) Tj [(A) -250 (A)] TJ ET\n"
    tounicode = to_unicode(b"1 begincodespacerange\n<00> <FF>\nendcodespacerange\n",
                           b"1 beginbfchar\n<41> <0041>\nendbfchar\n")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Font << /T3 5 0 R >> >>")),
        (4, stream(b"", content)),
        (5, b"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 750 750] /FontMatrix [0.001 0 0 0.001 0 0]"
            b" /CharProcs << /A 6 0 R >> /Encoding << /Type /Encoding /Differences [65 /A] >>"
            b" /FirstChar 65 /LastChar 65 /Widths [750] /Resources << >> /ToUnicode 7 0 R >>"),
        (6, stream(b"", b"750 0 0 0 750 750 d1 0 0 750 750 re f")),
        (7, tounicode),
    ])


def gen_layout_figures() -> bytes:
    """Figure and caption detection (spec story 36, issue #190) over two untagged pages in Helvetica 10 (headings in
    Helvetica-Bold). Page 1: a bar chart drawn with paths (8.5.2 m/l/re, 8.5.3 S/f: two axis lines, four filled bars, tick marks)
    with the quarter labels under its axis and a legend inside it, captioned below (Figure 1:); a paragraph that starts with
    "Figure 1 shows" (a reference, not a caption); a ruled table captioned above (Table 1:); a 2x2 RGB image XObject (8.9.5)
    scaled to 120 x 90, captioned below (Figure 2.); a closing paragraph. Page 2: an 8x8 DeviceGray image standing for a scan
    with two lines of invisible text (9.3.6 rendering mode 3) over it, as a recogniser lays them, captioned below; then a line
    shown in a Type 3 font (9.6.4) whose glyphs (a filled square and a triangle) have names outside the Adobe Glyph List and no
    ToUnicode CMap (9.10.2), so their text is unknown."""
    def text(font, x, y, value):
        return b"BT /F%d 10 Tf %d %d Td (%s) Tj ET" % (font, x, y, value)

    def line(x1, y1, x2, y2):
        return b"%d %d m %d %d l S" % (x1, y1, x2, y2)

    page1 = [b"BT /F2 16 Tf 72 740 Td (Detected Figures) Tj ET",
             text(1, 72, 712, b"This page tests figure detection from vector drawings and from"),
             text(1, 72, 700, b"images, with captions found by their labels."),
             b"0.5 w", line(100, 540, 100, 680), line(100, 540, 380, 540)]
    for index, (height, colour) in enumerate([(60, b"0.2 0.4 0.8"), (100, b"0.8 0.3 0.2"), (80, b"0.3 0.7 0.3"),
                                              (120, b"0.9 0.7 0.1")]):
        x = 120 + 60 * index
        page1 += [b"%s rg %d 540 40 %d re f 0 g" % (colour, x, height), line(x + 20, 540, x + 20, 536),
                  text(1, x + 14, 528, b"Q%d" % (index + 1))]
    page1 += [text(1, 330, 666, b"Sales"),
              text(1, 72, 505, b"Figure 1: Quarterly sales drawn as a bar chart."),
              text(1, 72, 476, b"Figure 1 shows sales by quarter; the paragraph after it is running"),
              text(1, 72, 464, b"text that refers to the figure and is not a caption.")]
    page1 += [text(1, 72, 436, b"Table 1: Fruit prices."), b"0.5 w",
              line(72, 426, 300, 426), line(72, 408, 300, 408), line(72, 390, 300, 390), line(72, 372, 300, 372),
              line(72, 426, 72, 372), line(186, 426, 186, 372), line(300, 426, 300, 372),
              text(2, 77, 413, b"Fruit"), text(2, 191, 413, b"Price"),
              text(1, 77, 395, b"Apples"), text(1, 191, 395, b"1.20"),
              text(1, 77, 377, b"Pears"), text(1, 191, 377, b"0.95")]
    page1 += [b"q 120 0 0 90 72 230 cm /Im1 Do Q",
              text(1, 72, 212, b"Figure 2. A raster image placed by its matrix."),
              text(1, 72, 180, b"A closing paragraph ends the page.")]
    page2 = [b"BT /F2 16 Tf 72 740 Td (Scanned and Type 3 Text) Tj ET",
             b"q 300 0 0 200 72 480 cm /Im2 Do Q",
             b"q BT 3 Tr /F1 10 Tf 90 640 Td (Recognised text laid over) Tj 0 -20 Td (a scanned image.) Tj ET Q",
             text(1, 72, 462, b"Figure 3: A scan with its recognised text."),
             text(1, 72, 420, b"The line below is set in a Type 3 font without Unicode:"),
             b"BT /T3 10 Tf 72 380 Td (\001\002\001\002) Tj ET"]
    fonts = b"/Font << /F1 5 0 R /F2 6 0 R >>"
    rgb = bytes([200, 40, 40, 40, 160, 40, 40, 40, 200, 220, 200, 40])
    gray = bytes((17 * (row + column)) % 256 for row in range(8) for column in range(8))
    return simple_file([
        (1, catalog()),
        (2, pages([3, 7])),
        (3, page(contents=4, resources=False, extra=b" /Resources << %s /XObject << /Im1 9 0 R >> >>" % fonts)),
        (4, stream(b"", b"\n".join(page1))),
        (5, HELVETICA),
        (6, b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
        (7, page(contents=8, resources=False,
                 extra=b" /Resources << /Font << /F1 5 0 R /F2 6 0 R /T3 11 0 R >> /XObject << /Im2 10 0 R >> >>")),
        (8, stream(b"", b"\n".join(page2))),
        (9, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8", rgb)),
        (10, stream(b"/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 8", gray)),
        (11, b"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 750 750] /FontMatrix [0.001 0 0 0.001 0 0]"
             b" /CharProcs << /T3box 12 0 R /T3peak 13 0 R >> /Encoding << /Type /Encoding /Differences [1 /T3box /T3peak] >>"
             b" /FirstChar 1 /LastChar 2 /Widths [1000 1000] >>"),
        (12, stream(b"", b"1000 0 0 0 750 750 d1 0 0 750 750 re f")),
        (13, stream(b"", b"1000 0 0 0 750 750 d1 0 0 m 375 750 l 750 0 l f")),
    ])


# ---------------------------------------------------------------------------
# Borderless tables (issue #659): a measured corpus for table detection from white space
# ---------------------------------------------------------------------------

# Helvetica advance widths (AFM, 1/1000 em) for printable ASCII 32-126, in code order; used to align text right or centre.
HELVETICA_ASCII_WIDTHS = [
    278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
    556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
    1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
    667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
    333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
    556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
]


def helvetica_width(text: str, size: float) -> float:
    return sum(HELVETICA_ASCII_WIDTHS[ord(c) - 32] for c in text) * size / 1000


def pdf_literal(text: str) -> bytes:
    """7.3.4.2 literal string: backslash, parentheses escaped."""
    return text.encode("ascii").replace(b"\\", b"\\\\").replace(b"(", b"\\(").replace(b")", b"\\)")


class BCell:
    """A cell of a borderless table: its text (lines split by a line feed), how many columns it spans, an indent, bold."""

    def __init__(self, text: str, span: int = 1, indent: float = 0, bold: bool | None = None):
        self.text, self.span, self.indent, self.bold = text, span, indent, bold


class BTable:
    """A table drawn from white space alone. ``columns`` are (anchor, align): the left edge for "l", the right edge for "r", the
    centre for "c". Each row is (cells, bold) with a cell per column (or fewer, spans covering the rest); a cell is a str, None
    (empty) or a BCell. ``header`` rows are drawn bold and repeated at the top of each later page. ``csv`` is False for content
    that only looks like it may be a table (the ground truth then has no table)."""

    def __init__(self, columns, rows, header=1, size=10, pitch=14, bold_header=True, csv_table=True):
        self.columns, self.rows, self.header, self.size, self.pitch = columns, rows, header, size, pitch
        self.bold_header, self.csv_table = bold_header, csv_table

    def truth(self) -> list[list[str]]:
        """The grid a reader sees: header once, spanned positions empty after the first, cell lines joined by a space."""
        grid = []
        for cells, _ in self.rows:
            out = []
            for cell in cells:
                c = cell if isinstance(cell, BCell) else BCell(cell or "")
                out.append(" ".join(c.text.split("\n")))
                out.extend([""] * (c.span - 1))
            out.extend([""] * (len(self.columns) - len(out)))
            grid.append(out)
        return grid


def draw_cells(table: BTable, cells, bold_row: bool, y: float) -> tuple[list[bytes], int]:
    """Draws one row at baseline y; returns the content and how many lines it took."""
    parts, column, lines = [], 0, 1
    for cell in cells:
        c = cell if isinstance(cell, BCell) else BCell(cell or "")
        bold = c.bold if c.bold is not None else bold_row
        first_anchor, align = table.columns[column]
        last_anchor, last_align = table.columns[column + c.span - 1]
        for index, text in enumerate(c.text.split("\n") if c.text else []):
            width = helvetica_width(text, table.size)
            if c.span > 1:
                # A cell over several columns is centred over them: from the first column's left to the last column's right.
                left = first_anchor if align == "l" else first_anchor - (width if align == "r" else width / 2)
                right = last_anchor if last_align == "r" else last_anchor + (helvetica_width("0000", table.size) if last_align == "l" else 0)
                x = (left + right) / 2 - width / 2
            elif align == "l":
                x = first_anchor + c.indent
            elif align == "r":
                x = first_anchor - width
            else:
                x = first_anchor - width / 2
            parts.append(b"BT /F%d %g Tf %.2f %.2f Td (%s) Tj ET" % (2 if bold else 1, table.size, x, y - index * table.pitch, pdf_literal(text)))
            lines = max(lines, index + 1)
        column += c.span
    return parts, lines


def text_lines(lines: list[str], x: float, y: float, size: float = 10, pitch: float = 13) -> tuple[list[bytes], float]:
    parts = [b"BT /F1 %g Tf %.2f %.2f Td (%s) Tj ET" % (size, x, y - i * pitch, pdf_literal(line)) for i, line in enumerate(lines)]
    return parts, y - len(lines) * pitch


def borderless_file(title: str, before: list[str], table: BTable | None, after: list[str], rows_per_page: int | None = None,
                    extra=None) -> tuple[bytes, bytes]:
    """An untagged Letter file in Helvetica 10 (header rows in Helvetica-Bold): a title, a paragraph, a table drawn from white space
    alone (no rulings, 8.5), a closing paragraph. With ``rows_per_page`` the body rows continue on further pages under a repeated
    header. ``extra(page_index)`` returns more content for a page. Returns the file and its ground-truth CSV (RFC 4180, CR LF)."""
    pages_content: list[list[bytes]] = [[b"BT /F2 14 Tf 72 730 Td (%s) Tj ET" % pdf_literal(title)]]
    body, y = text_lines(before, 72, 704)
    pages_content[0] += body
    if table is not None:
        header_rows, body_rows = table.rows[:table.header], table.rows[table.header:]
        chunks = [body_rows] if rows_per_page is None else [body_rows[i:i + rows_per_page] for i in range(0, len(body_rows), rows_per_page)]
        y -= 16
        for page_index, chunk in enumerate(chunks):
            if page_index > 0:
                pages_content.append([])
                y = 740
            for cells, bold in header_rows:
                parts, lines = draw_cells(table, cells, bold, y)
                pages_content[-1] += parts
                y -= table.pitch * lines
            for cells, bold in chunk:
                parts, lines = draw_cells(table, cells, bold, y)
                pages_content[-1] += parts
                y -= table.pitch * lines
        y -= 16
    body, y = text_lines(after, 72, y)
    pages_content[-1] += body
    if extra is not None:
        for index, content in enumerate(pages_content):
            content += extra(index)
    fonts = b" /Resources << /Font << /F1 %d 0 R /F2 %d 0 R >> >>"
    count = len(pages_content)
    font1, font2 = 3 + 2 * count, 4 + 2 * count
    objects = [(1, catalog()), (2, pages([3 + 2 * i for i in range(count)]))]
    for i, content in enumerate(pages_content):
        objects.append((3 + 2 * i, page(contents=4 + 2 * i, resources=False, extra=fonts % (font1, font2))))
        objects.append((4 + 2 * i, stream(b"", b"\n".join(content))))
    objects += [(font1, HELVETICA), (font2, b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>")]
    csv_text = ""
    if table is not None and table.csv_table:
        import csv
        import io
        out = io.StringIO()
        csv.writer(out, lineterminator="\r\n").writerows(table.truth())
        csv_text = out.getvalue()
    return simple_file(objects), csv_text.encode("ascii")


def money(cents: int, parens: bool = False) -> str:
    sign = "-" if cents < 0 else ""
    text = "{:,}.{:02d}".format(abs(cents) // 100, abs(cents) % 100)
    return ("(%s)" % text) if (parens and cents < 0) else sign + text


PROSE = [
    "The figures below are illustrative and were generated for testing; they describe",
    "no real account, company or person.",
]
CLOSING = ["The table ends above; this closing paragraph is running text."]


def bt_bank_statement(two_pages: bool = False) -> tuple[bytes, bytes]:
    """A bank statement: date, description, debit, credit, balance; empty debit or credit cells; amounts right-aligned. On one page
    the descriptions start 5 points after the dates, the tightest gutter of the corpus; the two-page statement leaves 25."""
    columns = [(72, "l"), (150 if two_pages else 130, "l"), (380, "r"), (450, "r"), (530, "r")]
    descriptions = ["Opening balance", "Grocery store", "Salary deposit", "Electric utility", "Coffee shop", "Rent payment",
                    "Interest earned", "Bookshop", "Transfer from savings", "Pharmacy", "Restaurant", "Fuel station",
                    "Phone bill", "Refund received", "Cinema tickets", "Hardware store", "Insurance premium", "Bakery",
                    "Gift received", "Water utility", "Parking", "Bank fee", "Online order", "Dividend"]
    count = 24 if two_pages else 12
    balance, rows = 152034, [(["Date", "Description", "Debit", "Credit", "Balance"], True)]
    for n in range(count):
        amount = ((n * 7919) % 24000) + 350
        credit = n % 4 == 2 or n == 0
        if n == 0:
            rows.append((["2026-03-01", descriptions[0], None, None, money(balance)], False))
            continue
        balance += amount if credit else -amount
        rows.append((["2026-03-%02d" % (1 + n), descriptions[n], None if credit else money(amount), money(amount) if credit else None,
                      money(balance)], False))
    table = BTable(columns, rows)
    title = "Statement of Account, March 2026" + (" (two pages)" if two_pages else "")
    return borderless_file(title, PROSE, table, CLOSING if not two_pages else [], rows_per_page=14 if two_pages else None)


def bt_price_list() -> tuple[bytes, bytes]:
    columns = [(72, "l"), (150, "l"), (400, "l"), (530, "r")]
    names = ["Hex bolt M6 x 20", "Hex bolt M8 x 30", "Washer M6", "Washer M8", "Wing nut M6", "Wood screw 4 x 40",
             "Wall plug 6 mm", "Cable tie 200 mm", "Hinge 75 mm", "Shelf bracket", "Door handle", "Hook 50 mm",
             "Chain 5 mm", "Rope 8 mm", "Padlock 40 mm"]
    units = ["box 100", "box 50", "box 200", "box 200", "box 50", "box 100", "box 100", "pack 100", "pair", "each", "each",
             "pack 10", "metre", "metre", "each"]
    rows = [(["Code", "Description", "Unit", "Price"], True)]
    for n, (name, unit) in enumerate(zip(names, units)):
        rows.append((["HW-%04d" % (101 + n * 3), name, unit, money(199 + (n * 3571) % 4500)], False))
    return borderless_file("Hardware Price List, Spring 2026", PROSE, BTable(columns, rows), CLOSING)


def bt_financial_statement() -> tuple[bytes, bytes]:
    """An income statement: line items, sub-items indented under them, totals in bold, two years right-aligned."""
    columns = [(72, "l"), (430, "r"), (520, "r")]
    rows = [(["", "2026", "2025"], True),
            (["Revenue", "", ""], True),
            ([BCell("Product sales", indent=12), "1,204.5", "1,098.2"], False),
            ([BCell("Services", indent=12), "310.8", "287.4"], False),
            ([BCell("Total revenue", bold=True), BCell("1,515.3", bold=True), BCell("1,385.6", bold=True)], False),
            (["Operating expenses", "", ""], True),
            ([BCell("Cost of sales", indent=12), "(612.0)", "(574.9)"], False),
            ([BCell("Salaries", indent=12), "(402.7)", "(371.3)"], False),
            ([BCell("Depreciation", indent=12), "(58.1)", "(55.0)"], False),
            ([BCell("Other", indent=12), "(41.6)", "(39.8)"], False),
            ([BCell("Total expenses", bold=True), BCell("(1,114.4)", bold=True), BCell("(1,041.0)", bold=True)], False),
            ([BCell("Operating profit", bold=True), BCell("400.9", bold=True), BCell("344.6", bold=True)], False),
            ([BCell("Finance costs", indent=12), "(22.3)", "(25.1)"], False),
            ([BCell("Profit before tax", bold=True), BCell("378.6", bold=True), BCell("319.5", bold=True)], False)]
    return borderless_file("Income Statement (in thousands)", PROSE, BTable(columns, rows), CLOSING)


def bt_merged_header() -> tuple[bytes, bytes]:
    """Two header rows: Revenue and Costs each centred over their Q1 and Q2 columns."""
    columns = [(72, "l"), (250, "r"), (310, "r"), (400, "r"), (460, "r")]
    rows = [(["Region", BCell("Revenue", span=2), BCell("Costs", span=2)], True),
            (["", "Q1", "Q2", "Q1", "Q2"], True)]
    for n, region in enumerate(["North", "South", "East", "West", "Central", "Islands"]):
        rows.append(([region] + [str(100 + (n * 37 + k * 53) % 400) for k in range(4)], False))
    return borderless_file("Quarterly Revenue and Costs by Region", PROSE, BTable(columns, rows, header=2), CLOSING)


def bt_two_column_prose() -> tuple[bytes, bytes]:
    """Not a table: a page of running text in two columns, whose gutter crosses every line."""
    left = ["Two columns of running text share this", "page. The gutter between them is wide",
            "and crosses every line, as it would in", "a table, but each line is a run of words", "that wraps into the next one.",
            "A reader goes down the left column", "first and then down the right one.", "Nothing here lines up in cells."]
    right = ["The right column goes on with the", "same text. Its lines are as long as the", "lines on the left, and they wrap the",
             "same way: words fill a line, then the", "next line takes over.", "Detection should read this page as", "two columns of paragraphs and find",
             "no table on it at all."]
    def extra(index):
        a, _ = text_lines(left, 72, 680)
        b, _ = text_lines(right, 320, 680)
        return a + b
    return borderless_file("Two Columns, No Table", [], None, [], extra=extra)


def bt_definition_list() -> tuple[bytes, bytes]:
    """Not a table: terms in a left column and multi-line definitions of running text beside them."""
    terms = [("Ledger", ["The book of accounts in which every transaction", "is recorded under the account it affects."]),
             ("Journal", ["The book of first entry, where transactions are", "written down in the order they happen."]),
             ("Accrual", ["Revenue or expense recognized when it is earned", "or incurred, not when cash changes hands."]),
             ("Reconciliation", ["The comparison of two records of the same", "account to make sure that they agree."])]
    def extra(index):
        parts, y = [], 680
        for term, lines in terms:
            parts.append(b"BT /F2 10 Tf 72 %d Td (%s) Tj ET" % (y, pdf_literal(term)))
            body, _ = text_lines(lines, 180, y)
            parts += body
            y -= 13 * len(lines) + 10
        return parts
    return borderless_file("Glossary", [], None, [], extra=extra)


def bt_simple(title, columns, header, body, header_rows=1, size=10, pitch=14, bold_header=True, before=None, after=None):
    rows = [(h, bold_header) for h in header] + [(r, False) for r in body]
    return borderless_file(title, PROSE if before is None else before, BTable(columns, rows, header=header_rows, size=size, pitch=pitch,
                                                                              bold_header=bold_header), CLOSING if after is None else after)


def bt_timetable():
    stops = ["Central Station", "Market Square", "Hospital", "University", "Riverside", "Airport"]
    times = [[(6 * 60 + 10 + 30 * k + 7 * s) for k in range(6)] for s in range(len(stops))]
    columns = [(72, "l")] + [(250 + 52 * k, "r") for k in range(6)]
    body = [[stop] + ["%02d:%02d" % divmod(t, 60) for t in row] for stop, row in zip(stops, times)]
    return bt_simple("Bus Line 7, Weekday Departures", columns, [["Stop"] + ["Trip %d" % (k + 1) for k in range(6)]], body)


def bt_grade_report():
    columns = [(72, "l"), (260, "r"), (330, "r"), (410, "r"), (490, "r")]
    names = ["Avery", "Blake", "Casey", "Devon", "Emery", "Finley", "Gray", "Harper", "Indigo", "Jordan"]
    body = []
    for n, name in enumerate(names):
        marks = [55 + (n * 13 + k * 29) % 45 for k in range(3)]
        body.append([name] + [str(m) for m in marks] + ["%.1f" % (sum(marks) / 3)])
    return bt_simple("Term Grades", columns, [["Student", "Math", "Physics", "Chemistry", "Average"]], body)


def bt_inventory():
    columns = [(72, "l"), (140, "l"), (340, "r"), (410, "r"), (440, "l")]
    items = ["Copy paper A4", "Toner black", "Toner color", "Stapler", "Staples box", "Envelopes C5", "Folders", "Markers",
             "Notebooks", "Labels"]
    body = [["SKU-%03d" % (10 + n), item, str((n * 47) % 120), str(10 + (n * 5) % 30), "Aisle %d, bin %d" % (1 + n % 4, 1 + n)]
            for n, item in enumerate(items)]
    return bt_simple("Stationery Inventory", columns, [["SKU", "Name", "On hand", "Reorder", "Location"]], body)


def bt_invoice_lines():
    columns = [(90, "r"), (110, "l"), (440, "r"), (530, "r")]
    lines = [("Consulting, March", 12, 15000), ("Travel expenses", 1, 48210), ("Software license", 3, 9900),
             ("Training session", 2, 35000), ("Support plan", 1, 120000)]
    body, total = [], 0
    for desc, qty, unit in lines:
        body.append([str(qty), desc, money(unit), money(qty * unit)])
        total += qty * unit
    body += [["", "Subtotal", "", money(total)], ["", "Tax 8%", "", money(total * 8 // 100)], ["", "Total", "", money(total + total * 8 // 100)]]
    return bt_simple("Invoice 2026-0412", columns, [["Qty", "Description", "Unit price", "Amount"]], body)


def bt_currency_rates():
    columns = [(72, "l"), (250, "l"), (400, "r"), (500, "r")]
    rates = [("Euro", "EUR", 0.9132), ("Pound sterling", "GBP", 0.7811), ("Yen", "JPY", 151.42), ("Swiss franc", "CHF", 0.8854),
             ("Canadian dollar", "CAD", 1.3627), ("Australian dollar", "AUD", 1.5240), ("Krona", "SEK", 10.481), ("Rand", "ZAR", 18.233)]
    body = [[name, code, "%.4f" % (rate * 0.99), "%.4f" % (rate * 1.01)] for name, code, rate in rates]
    return bt_simple("Exchange Rates per US Dollar", columns, [["Currency", "Code", "Buy", "Sell"]], body)


def bt_standings():
    columns = [(72, "l"), (260, "r"), (290, "r"), (320, "r"), (350, "r"), (390, "r")]
    teams = ["Harbor City", "Northfield", "Lakeside", "Westbrook", "Pinecrest", "Riverton", "Stonebridge", "Elmwood"]
    body = []
    for n, team in enumerate(teams):
        w, d = 12 - n, (n * 3) % 5
        lost = 20 - w - d
        body.append([team, "20", str(w), str(d), str(lost), str(3 * w + d)])
    return bt_simple("League Standings", columns, [["Team", "P", "W", "D", "L", "Pts"]], body)


def bt_multiline_cells():
    """A description column whose cells wrap onto a second line, the other columns on the first line only."""
    columns = [(72, "l"), (140, "l"), (400, "r"), (490, "r")]
    body = [["2026-01", BCell("Annual maintenance of the\nheating system"), "1", money(42000)],
            ["2026-02", BCell("Window cleaning"), "4", money(6000)],
            ["2026-03", BCell("Replacement of two exterior\ndoor locks and keys"), "2", money(18550)],
            ["2026-04", BCell("Garden service"), "1", money(9000)],
            ["2026-05", BCell("Roof inspection after the\nspring storm, with report"), "1", money(25000)],
            ["2026-06", BCell("Pest control"), "1", money(7500)]]
    return bt_simple("Maintenance Log", columns, [["Month", "Work", "Visits", "Cost"]], body)


def bt_quoting():
    """Cell text holding commas and quotation marks, which the CSV must quote."""
    columns = [(72, "l"), (230, "l"), (420, "r")]
    body = [["Smith, Jane", 'Said "yes" at once', "12"], ["Ito, Ken", "Asked for more time", "7"],
            ["O'Neil, Pat", 'Quoted "fair, but late"', "9"], ["Garcia, Luz", "No reply", "0"],
            ["Novak, Eva", 'Marked "urgent"', "15"]]
    return bt_simple("Survey Replies", columns, [["Name", "Comment", "Score"]], body)


def bt_distance_matrix():
    cities = ["Aston", "Bexley", "Corby", "Dover", "Exeter", "Frome"]
    columns = [(72, "l")] + [(200 + 60 * k, "r") for k in range(len(cities))]
    body = [[a] + ["-" if i == j else str(10 + (i * 31 + j * 17 + abs(i - j) * 23) % 290) for j in range(len(cities))]
            for i, a in enumerate(cities)]
    return bt_simple("Road Distances (km)", columns, [[""] + cities], body)


def bt_sparse():
    """Many empty cells: a schedule where most slots are free."""
    columns = [(72, "l")] + [(190 + 80 * k, "l") for k in range(5)]
    slots = {(0, 0): "Standup", (0, 2): "Standup", (1, 1): "Review", (2, 4): "Demo", (3, 0): "Planning", (3, 3): "1:1",
             (4, 2): "Workshop", (5, 1): "Lunch talk", (5, 4): "Retro"}
    body = [["%02d:00" % (9 + h)] + [slots.get((h, d)) for d in range(5)] for h in range(6)]
    return bt_simple("Team Calendar, Week 14", columns, [["Time", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]], body)


def bt_accounting_negatives():
    columns = [(72, "l"), (330, "r"), (420, "r"), (510, "r")]
    accounts = ["Cash", "Receivables", "Inventory", "Prepaid", "Payables", "Accrued wages", "Deferred revenue", "Loans"]
    body = []
    for n, account in enumerate(accounts):
        opening = (n * 2741 % 9000 + 500) * (1 if n < 4 else -1)
        change = ((n * 1913) % 3000 - 1500)
        body.append([account, money(opening * 100, parens=True), money(change * 100, parens=True), money((opening + change) * 100, parens=True)])
    return bt_simple("Balance Movements", columns, [["Account", "Opening", "Change", "Closing"]], body)


def bt_wide_table():
    columns = [(50, "l")] + [(170 + 56 * k, "r") for k in range(7)]
    metrics = ["Visitors", "Sign-ups", "Orders", "Returns", "Tickets", "Refunds", "Reviews", "Shares", "Bounces"]
    body = [[m] + [str((i * 997 + k * 131) % 9000 + 100) for k in range(7)] for i, m in enumerate(metrics)]
    return bt_simple("Weekly Metrics", columns, [["Metric", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"]], body, size=8, pitch=11)


def bt_footnotes():
    columns = [(72, "l"), (300, "r"), (400, "r")]
    body = [["Wheat", "3.2", "4.1"], ["Barley", "2.7", "3.0"], ["Oats", "1.9", "2.2"], ["Rye", "1.1", "1.4"], ["Maize", "5.6", "6.3"]]
    after = ["1 Yields in tonnes per hectare, averaged over all reporting farms.", "2 The 2026 figures are provisional."]
    return bt_simple("Crop Yields", columns, [["Crop", "2025 (1)", "2026 (2)"]], body, after=after)


def bt_plain_header():
    """A header row in the body font: only its words over columns of numbers set it apart."""
    columns = [(72, "l"), (280, "r"), (370, "r"), (460, "r")]
    body = [["Alpine", "1,820", "2,105", "2,390"], ["Coastal", "960", "1,040", "1,215"], ["Desert", "430", "512", "601"],
            ["Forest", "2,210", "2,330", "2,480"], ["Prairie", "1,105", "1,190", "1,322"], ["Tundra", "88", "97", "104"]]
    return bt_simple("Visitors by Park Type", columns, [["Park type", "2024", "2025", "2026"]], body, bold_header=False)


def bt_centered_columns():
    columns = [(72, "l"), (280, "c"), (380, "c"), (480, "c")]
    body = [["Monday", "Open", "Open", "Closed"], ["Tuesday", "Open", "Closed", "Open"], ["Wednesday", "Closed", "Open", "Open"],
            ["Thursday", "Open", "Open", "Open"], ["Friday", "Open", "Closed", "Closed"], ["Saturday", "Closed", "Closed", "Open"]]
    return bt_simple("Branch Opening Days", columns, [["Day", "Downtown", "Harbor", "Hillside"]], body)


def bt_tight_gutters():
    """Columns only about 10 points apart, the narrowest white space the table has."""
    columns = [(72, "l"), (150, "r"), (190, "r"), (230, "r"), (270, "r"), (310, "r")]
    body = [["Batch %d" % (n + 1)] + [str(100 + (n * 41 + k * 67) % 900) for k in range(5)] for n in range(8)]
    return bt_simple("Sensor Readings", columns, [["Batch", "S1", "S2", "S3", "S4", "S5"]], body)


def bt_nutrition():
    """A label and value table of two columns, the values with units."""
    columns = [(72, "l"), (300, "r")]
    body = [["Energy", "1,046 kJ"], ["Fat", "8.2 g"], ["Saturated fat", "1.1 g"], ["Carbohydrate", "36.4 g"], ["Sugars", "4.9 g"],
            ["Fibre", "6.0 g"], ["Protein", "9.7 g"], ["Salt", "0.8 g"]]
    return bt_simple("Nutrition per 100 g", columns, [["Nutrient", "Amount"]], body)


def bt_fund_summary():
    """A short table of three columns, percentages right-aligned."""
    first_cols = [(72, "l"), (300, "r"), (400, "r")]
    first = [(["Fund", "Return", "Fee"], True)] + [([f, "%.1f%%" % r, "%.2f%%" % fee], False)
                                                  for f, r, fee in [("Growth", 7.4, 0.45), ("Income", 4.1, 0.30), ("Balanced", 5.6, 0.38),
                                                                    ("Index", 6.9, 0.05)]]
    return borderless_file("Fund Summary", PROSE, BTable(first_cols, first), CLOSING)


def bt_long_list():
    """A long table of 30 rows filling most of the page."""
    columns = [(72, "l"), (200, "l"), (420, "r"), (520, "r")]
    body = [["%04d" % (7000 + n * 13), ["Pending", "Shipped", "Delivered", "Returned"][n % 4], "2026-04-%02d" % (1 + n % 28),
             money(1999 + (n * 7333) % 50000)] for n in range(30)]
    return bt_simple("Order Status Report", columns, [["Order", "Status", "Date", "Total"]], body, pitch=13)


BORDERLESS_TABLES = {
    "bank-statement": bt_bank_statement,
    "bank-statement-two-pages": lambda: bt_bank_statement(two_pages=True),
    "price-list": bt_price_list,
    "financial-statement": bt_financial_statement,
    "merged-header": bt_merged_header,
    "two-column-prose": bt_two_column_prose,
    "definition-list": bt_definition_list,
    "timetable": bt_timetable,
    "grade-report": bt_grade_report,
    "inventory": bt_inventory,
    "invoice-lines": bt_invoice_lines,
    "currency-rates": bt_currency_rates,
    "standings": bt_standings,
    "multiline-cells": bt_multiline_cells,
    "quoting": bt_quoting,
    "distance-matrix": bt_distance_matrix,
    "sparse-schedule": bt_sparse,
    "accounting-negatives": bt_accounting_negatives,
    "wide-table": bt_wide_table,
    "footnotes": bt_footnotes,
    "plain-header": bt_plain_header,
    "centered-columns": bt_centered_columns,
    "tight-gutters": bt_tight_gutters,
    "nutrition": bt_nutrition,
    "fund-summary": bt_fund_summary,
    "order-status": bt_long_list,
}


def borderless_files() -> dict:
    """The borderless-table corpus: for each name, the PDF and its ground-truth CSV in tests/Corpus/borderless-tables/."""
    files = {}
    for name, gen in BORDERLESS_TABLES.items():
        files["borderless-tables/%s.pdf" % name] = (lambda g=gen: g()[0])
        files["borderless-tables/%s.csv" % name] = (lambda g=gen: g()[1])
    return files


def extraction_file(items: list[tuple], rules: list[tuple[int, int, int, int]] = ()) -> bytes:
    """An untagged Letter page in Helvetica (F1) and Helvetica-Bold (F2) for data extraction (issue #683). ``items`` are
    (font, size, x, y, text, align): align "r" puts the text's right edge at x (9.6.2.2 AFM widths). ``rules`` are lines
    (x1, y1, x2, y2) stroked 0.5 wide (8.5.2, 8.5.3.2)."""
    content = []
    for font, size, x, y, text, align in items:
        left = x - helvetica_width(text, size) if align == "r" else x
        content.append(b"BT /F%d %d Tf %.2f %d Td (%s) Tj ET" % (font, size, left, y, pdf_literal(text)))
    if rules:
        content.append(b"0.5 w")
        content += [b"%d %d m %d %d l S" % rule for rule in rules]
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Font << /F1 5 0 R /F2 6 0 R >> >>")),
        (4, stream(b"", b"\n".join(content))),
        (5, HELVETICA),
        (6, b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
    ])


def gen_extraction_invoice_a() -> bytes:
    """Invoice layout A: labels with their values to the right ("Invoice No.:", "Date:", "Due Date:" top right; "Subtotal",
    "Tax (8%)", "Total Due" under the table, amounts right-aligned), a "Bill To" block below its heading, and a ruled line-item
    table (Description, Qty, Unit Price, Amount). 9.6.2.2; 8.5.2; 14.8.4.8.3 (what table detection recovers)."""
    items = [
        (2, 16, 72, 730, "Acme Supplies Ltd.", "l"),
        (1, 10, 72, 714, "400 Industrial Way, Springfield", "l"),
        (2, 20, 72, 680, "INVOICE", "l"),
        (2, 10, 360, 730, "Invoice No.:", "l"), (1, 10, 440, 730, "INV-2026-0042", "l"),
        (2, 10, 360, 716, "Date:", "l"), (1, 10, 440, 716, "2026-03-14", "l"),
        (2, 10, 360, 702, "Due Date:", "l"), (1, 10, 440, 702, "2026-04-13", "l"),
        (2, 10, 72, 650, "Bill To", "l"),
        (1, 10, 72, 636, "Northwind Traders", "l"),
        (1, 10, 72, 622, "12 Harbor Road", "l"),
        (1, 10, 72, 608, "Portsmouth, NH 03801", "l"),
    ]
    rows = [("Description", "Qty", "Unit Price", "Amount"), ("Copy paper, A4, box", "4", "21.50", "86.00"),
            ("Toner cartridge", "2", "64.00", "128.00"), ("Desk organizer", "3", "12.25", "36.75")]
    top, pitch, xs = 570, 18, (72, 300, 360, 450, 540)
    rules = []
    for index in range(len(rows) + 1):
        rules.append((xs[0], top - pitch * index, xs[-1], top - pitch * index))
    for x in xs:
        rules.append((x, top, x, top - pitch * len(rows)))
    for index, cells in enumerate(rows):
        font, y = (2 if index == 0 else 1), top - pitch * index - 13
        items.append((font, 10, xs[0] + 5, y, cells[0], "l"))
        for column in (1, 2, 3):
            items.append((font, 10, xs[column + 1] - 5, y, cells[column], "r"))
    y = top - pitch * len(rows) - 24
    for label, amount in (("Subtotal", "250.75"), ("Tax (8%)", "20.06"), ("Total Due", "USD 270.81")):
        items += [(2, 10, 360, y, label, "l"), (1, 10, 535, y, amount, "r")]
        y -= 14
    items.append((1, 9, 72, 380, "Payment is due within 30 days. Thank you for your business.", "l"))
    return extraction_file(items, rules)


def gen_extraction_invoice_b() -> bytes:
    """Invoice layout B, the same kind of data placed differently: labels above their values in a band ("Invoice Number",
    "Invoice Date", "Amount Due"), the customer under "Customer", an unruled line-item table whose columns are Item, Quantity,
    Price and Total, and the total as "Balance Due" to the right of its label. 9.6.2.2; 14.8.4.8.3."""
    items = [
        (2, 18, 72, 730, "Globex Corporation", "l"),
        (1, 9, 72, 716, "Invoice", "l"),
        (2, 9, 72, 680, "Invoice Number", "l"), (1, 11, 72, 666, "B-77810", "l"),
        (2, 9, 230, 680, "Invoice Date", "l"), (1, 11, 230, 666, "March 14, 2026", "l"),
        (2, 9, 400, 680, "Amount Due", "l"), (1, 11, 400, 666, "$1,234.50", "l"),
        (2, 9, 72, 630, "Customer", "l"),
        (1, 10, 72, 616, "Initech LLC", "l"),
        (1, 10, 72, 602, "4120 Freidrich Lane, Austin, TX", "l"),
    ]
    rows = [("Item", "Quantity", "Price", "Total"), ("Consulting hours", "10", "95.00", "950.00"),
            ("Travel expenses", "1", "184.50", "184.50"), ("Report binding", "4", "25.00", "100.00")]
    for index, cells in enumerate(rows):
        font, y = (2 if index == 0 else 1), 560 - 16 * index
        items.append((font, 10, 72, y, cells[0], "l"))
        for x, cell in zip((330, 420, 520), cells[1:]):
            items.append((font, 10, x, y, cell, "r"))
    items += [(2, 10, 360, 480, "Balance Due", "l"), (1, 10, 520, 480, "$1,234.50", "r"),
              (1, 9, 72, 440, "Please quote the invoice number with your payment.", "l")]
    return extraction_file(items)


def gen_extraction_statement() -> bytes:
    """An account statement: "Account Number" and "Statement Period" with values to the right, opening and closing balances, and
    an unruled transaction table (Date, Description, Debit, Credit, Balance) with empty debit or credit cells. 9.6.2.2;
    14.8.4.8.3."""
    items = [
        (2, 16, 72, 730, "First Example Bank", "l"),
        (2, 12, 72, 706, "Account Statement", "l"),
        (2, 10, 72, 680, "Account Number:", "l"), (1, 10, 200, 680, "0012-3456-7890", "l"),
        (2, 10, 72, 666, "Statement Period:", "l"), (1, 10, 200, 666, "2026-02-01 to 2026-02-28", "l"),
        (2, 10, 360, 680, "Opening Balance", "l"), (1, 10, 540, 680, "1,000.00", "r"),
        (2, 10, 360, 666, "Closing Balance", "l"), (1, 10, 540, 666, "1,245.10", "r"),
    ]
    rows = [("Date", "Description", "Debit", "Credit", "Balance"),
            ("2026-02-03", "Salary deposit", "", "2,400.00", "3,400.00"),
            ("2026-02-05", "Rent payment", "1,850.00", "", "1,550.00"),
            ("2026-02-11", "Grocery store", "212.40", "", "1,337.60"),
            ("2026-02-19", "Electric utility", "96.50", "", "1,241.10"),
            ("2026-02-27", "Interest earned", "", "4.00", "1,245.10")]
    for index, cells in enumerate(rows):
        font, y = (2 if index == 0 else 1), 620 - 16 * index
        items += [(font, 10, 72, y, cells[0], "l"), (font, 10, 150, y, cells[1], "l")]
        for x, cell in zip((380, 460, 540), cells[2:]):
            if cell:
                items.append((font, 10, x, y, cell, "r"))
    items.append((1, 9, 72, 500, "Report any discrepancy within 60 days of the statement date.", "l"))
    return extraction_file(items)


def data_extraction_files() -> dict:
    """The data-extraction corpus (issue #683) in tests/Corpus/data-extraction/: two invoice layouts and a statement."""
    return {
        "data-extraction/invoice-a.pdf": gen_extraction_invoice_a,
        "data-extraction/invoice-b.pdf": gen_extraction_invoice_b,
        "data-extraction/statement.pdf": gen_extraction_statement,
    }


def gen_functions() -> bytes:
    """7.10 functions as Separation tint transforms (8.6.6.4), one rectangle per colour space.
    CS0: Type 0 (7.10.2), 8-bit, 1 in, 4 out (DeviceCMYK), Size [3], painted at 0.5 (the middle sample).
    CS1: Type 2 (7.10.3) N 1 to DeviceRGB, at 0.5. CS2: Type 2 N 2 to DeviceGray, at 0.5.
    CS3: Type 3 (7.10.4) stitching two Type 2 halves (N 1 and N 2) with Bounds [0.5] and Encode [0 1 1 0], at 0.75.
    CS4: Type 4 (7.10.5), the LogoGreen example of 8.6.6.4, at 0.5. CS5 shares CS1's indirect function, at 0.25."""
    spaces = [(b"Sampled", b"DeviceCMYK", 11, b"0.5"), (b"Linear", b"DeviceRGB", 12, b"0.5"),
              (b"Square", b"DeviceGray", 13, b"0.5"), (b"Stitched", b"DeviceGray", 14, b"0.75"),
              (b"LogoGreen", b"DeviceCMYK", 17, b"0.5"), (b"Shared", b"DeviceRGB", 12, b"0.25")]
    content = b""
    for i, (_, _, _, tint) in enumerate(spaces):
        x = 50 + (i % 3) * 180
        y = 550 if i < 3 else 350
        content += b"/CS%d cs %s scn %d %d 150 150 re f\n" % (i, tint, x, y)
    color_spaces = b" ".join(b"/CS%d %d 0 R" % (i, 5 + i) for i in range(len(spaces)))
    objects = [
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /ColorSpace << " + color_spaces + b" >> >>")),
        (4, stream(b"", content)),
    ]
    for i, (name, alternate, function, _) in enumerate(spaces):
        objects.append((5 + i, b"[/Separation /%s /%s %d 0 R]" % (name, alternate, function)))
    # Samples at t = 0, 0.5, 1: (0 0 0 0), (0.2 0.4 0 0), (1 0 0 0.2); 8-bit, Decode = Range = [0 1] x 4.
    samples = bytes([0, 0, 0, 0, 51, 102, 0, 0, 255, 0, 0, 51])
    objects += [
        (11, stream(b"/FunctionType 0 /Domain [0 1] /Range [0 1 0 1 0 1 0 1] /Size [3] /BitsPerSample 8", samples)),
        (12, b"<< /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [0 0 1] /N 1 >>"),
        (13, b"<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 2 >>"),
        (14, b"<< /FunctionType 3 /Domain [0 1] /Functions [15 0 R 16 0 R] /Bounds [0.5] /Encode [0 1 1 0] >>"),
        (15, b"<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >>"),
        (16, b"<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 2 >>"),
        (17, stream(b"/FunctionType 4 /Domain [0.0 1.0] /Range [0.0 1.0 0.0 1.0 0.0 1.0 0.0 1.0]",
                    b"{dup 0.84 mul\nexch 0.00 exch dup 0.44 mul exch 0.21 mul\n}")),
    ]
    return simple_file(objects)

# ---------------------------------------------------------------------------
# Colour spaces (clause 8.6)
# ---------------------------------------------------------------------------

def s15f16(value: float) -> bytes:
    """ICC.1:2022 4.6 s15Fixed16Number."""
    return struct.pack(">i", round(value * 65536))


def icc_profile(device_class: bytes, space: bytes, tags: list[tuple[bytes, bytes]], version: bytes = bytes([2, 0x10]),
                pcs: bytes = b"XYZ ") -> bytes:
    """An ICC profile, version 2.1 unless given (ICC.1:2022 7.2 header, 7.3 tag table): XYZ PCS unless given, D50 illuminant,
    the tags 4-byte aligned."""
    count = len(tags)
    offset = 128 + 4 + 12 * count
    table = struct.pack(">I", count)
    data = b""
    for sig, body in tags:
        table += sig + struct.pack(">II", offset + len(data), len(body))
        data += body + b"\x00" * (-len(body) % 4)
    size = 128 + len(table) + len(data)
    header = (struct.pack(">I", size) + b"\x00" * 4 + version + b"\x00\x00" + device_class + space + pcs
              + struct.pack(">6H", 2026, 1, 1, 0, 0, 0) + b"acsp" + b"\x00" * 24 + struct.pack(">I", 0)
              + s15f16(0.9642) + s15f16(1.0) + s15f16(0.8249) + b"\x00" * 48)
    assert len(header) == 128
    return header + table + data


def icc_desc(text: bytes) -> bytes:
    """ICC.1:2001 textDescriptionType (version 2 profiles): ASCII, empty Unicode and ScriptCode parts."""
    return b"desc" + b"\x00" * 4 + struct.pack(">I", len(text) + 1) + text + b"\x00" + b"\x00" * 8 + b"\x00" * 3 + b"\x00" * 67


def icc_xyz(x: float, y: float, z: float) -> bytes:
    return b"XYZ " + b"\x00" * 4 + s15f16(x) + s15f16(y) + s15f16(z)


def icc_gamma(gamma: float) -> bytes:
    """curveType with one entry, a u8Fixed8Number gamma."""
    return b"curv" + b"\x00" * 4 + struct.pack(">IH", 1, round(gamma * 256))


ICC_COPYRIGHT = b"text" + b"\x00" * 4 + b"No copyright, use freely\x00"


def icc_rgb_profile() -> bytes:
    """Display (mntr) RGB matrix/TRC profile: the sRGB primaries adapted to D50 (IEC 61966-2-1 Annex), gamma 2.2."""
    return icc_profile(b"mntr", b"RGB ", [
        (b"desc", icc_desc(b"Broadside RGB gamma 2.2")),
        (b"cprt", ICC_COPYRIGHT),
        (b"wtpt", icc_xyz(0.9642, 1.0, 0.8249)),
        (b"rXYZ", icc_xyz(0.4361, 0.2225, 0.0139)),
        (b"gXYZ", icc_xyz(0.3851, 0.7169, 0.0971)),
        (b"bXYZ", icc_xyz(0.1431, 0.0606, 0.7141)),
        (b"rTRC", icc_gamma(2.2)),
        (b"gTRC", icc_gamma(2.2)),
        (b"bTRC", icc_gamma(2.2)),
    ])


def icc_gray_profile() -> bytes:
    """Display (mntr) GRAY profile: a gamma 2.2 tone curve."""
    return icc_profile(b"mntr", b"GRAY", [
        (b"desc", icc_desc(b"Broadside gray gamma 2.2")),
        (b"cprt", ICC_COPYRIGHT),
        (b"wtpt", icc_xyz(0.9642, 1.0, 0.8249)),
        (b"kTRC", icc_gamma(2.2)),
    ])


D65 = b"/WhitePoint [0.9505 1 1.089]"
SRGB_MATRIX = b"/Matrix [0.4124 0.2126 0.0193 0.3576 0.7152 0.1192 0.1805 0.0722 0.9505]"


def colour_rects(entries: list[tuple[bytes, bytes]], columns: int = 4) -> bytes:
    """One 100 x 100 rectangle per (colour space resource, colour operator text), left to right, top to bottom."""
    content = b""
    for i, (name, colour) in enumerate(entries):
        x = 40 + (i % columns) * 140
        y = 640 - (i // columns) * 140
        content += b"/%s cs %s %d %d 100 100 re f\n" % (name, colour, x, y)
    return content


def gen_colorspace_families() -> bytes:
    """8.6.3 Table 61: one ColorSpace resource per family and one filled rectangle each (8.6.4 to 8.6.6), in reading order:
    CS0 DeviceGray 0.5; CS1 DeviceRGB 1 0 0; CS2 DeviceCMYK 0 1 0 0; CS3 CalGray (D65, gamma 2.2) 0.5; CS4 CalRGB (D65, sRGB
    primaries, gamma 2.2) 0 0 1; CS5 Lab (D50) 50 60 40; CS6 ICCBased RGB (an ICC v2 mntr matrix/TRC profile, /Alternate
    /DeviceRGB) 0 1 0; CS7 ICCBased GRAY (gamma 2.2, no Alternate) 0.25; CS8 Indexed DeviceRGB, index 2 of red, green, blue;
    CS9 Separation /Spot to DeviceCMYK (Type 2, C1 [0 0.4 1 0]) at 1; CS10 DeviceN [/Cyan /Magenta] to DeviceCMYK (Type 4
    {0 0}) at 1 0.4 (both CMYK values are IT8.7/3 patches measured in CGATS TR 001); CS11 [/Pattern /DeviceRGB] with the uncoloured tiling pattern P0 (a 10 x 10 cell, half filled) in 0 0.5 0."""
    entries = [(b"CS%d" % i, colour) for i, colour in enumerate([
        b"0.5 sc", b"1 0 0 sc", b"0 1 0 0 sc", b"0.5 sc", b"0 0 1 sc", b"50 60 40 sc", b"0 1 0 scn", b"0.25 scn",
        b"2 sc", b"1 scn", b"1 0.4 scn", b"0 0.5 0 /P0 scn"])]
    spaces = [
        b"/DeviceGray", b"/DeviceRGB", b"/DeviceCMYK",
        b"[/CalGray << " + D65 + b" /Gamma 2.2 >>]",
        b"[/CalRGB << " + D65 + b" /Gamma [2.2 2.2 2.2] " + SRGB_MATRIX + b" >>]",
        b"[/Lab << /WhitePoint [0.9642 1 0.8249] /Range [-128 127 -128 127] >>]",
        b"[/ICCBased 6 0 R]", b"[/ICCBased 7 0 R]",
        b"[/Indexed /DeviceRGB 2 <FF0000 00FF00 0000FF>]",
        b"[/Separation /Spot /DeviceCMYK << /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 0.4 1 0] /N 1 >>]",
        b"[/DeviceN [/Cyan /Magenta] /DeviceCMYK 8 0 R]",
        b"[/Pattern /DeviceRGB]",
    ]
    resources = (b"<< /ColorSpace << " + b" ".join(b"/CS%d %s" % (i, s) for i, s in enumerate(spaces))
                 + b" >> /Pattern << /P0 5 0 R >> >>")
    rgb = icc_rgb_profile()
    gray = icc_gray_profile()
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", colour_rects(entries))),
        (5, stream(b"/PatternType 1 /PaintType 2 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 /Resources << >>",
                   b"0 0 10 5 re f")),
        (6, stream(b"/N 3 /Alternate /DeviceRGB", rgb)),
        (7, stream(b"/N 1", gray)),
        (8, stream(b"/FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1 0 1]", b"{0 0}")),
    ], binary=True)


def gen_color_operators() -> bytes:
    """8.6.8 Table 73: all twelve colour operators, each followed by a filled and stroked rectangle (B), in reading order:
    (1) 0.25 G 0.75 g; (2) 1 0 0 RG 0 0 1 rg; (3) 0 0 0 1 K 0 1 0 0 k; (4) /CS0 CS 0.2 SC /CS0 cs 0.8 sc with CS0 CalGray;
    (5) /CS1 CS /CS1 cs with CS1 Separation (CS resets both colours to the initial tint 1.0); (6) /CS1 CS 0.5 SCN /CS1 cs
    0.25 scn; (7) /CS2 CS 0 0 1 /P0 SCN /CS2 cs 1 0 0 /P0 scn with CS2 [/Pattern /DeviceRGB] and the uncoloured tiling pattern
    P0; (8) /DeviceCMYK CS /DeviceRGB cs (initial colours 0 0 0 1 and 0 0 0). Then an inline image (8.9.7 Tables 91-92) in
    the abbreviated Indexed space /CS [/I /RGB 1 <FF0000 0000FF>], two pixels: red, blue."""
    ops = [b"0.25 G 0.75 g", b"1 0 0 RG 0 0 1 rg", b"0 0 0 1 K 0 1 0 0 k", b"/CS0 CS 0.2 SC /CS0 cs 0.8 sc",
           b"/CS1 CS /CS1 cs", b"/CS1 CS 0.5 SCN /CS1 cs 0.25 scn", b"/CS2 CS 0 0 1 /P0 SCN /CS2 cs 1 0 0 /P0 scn",
           b"/DeviceCMYK CS /DeviceRGB cs"]
    content = b"8 w\n"
    for i, op in enumerate(ops):
        x = 40 + (i % 4) * 140
        y = 640 - (i // 4) * 140
        content += b"%s %d %d 100 100 re B\n" % (op, x, y)
    content += b"q 200 0 0 100 40 300 cm BI /W 2 /H 1 /CS [/I /RGB 1 <FF0000 0000FF>] /BPC 8 ID \x00\x01 EI Q\n"
    resources = (b"<< /ColorSpace << /CS0 [/CalGray << " + D65 + b" >>] "
                 b"/CS1 [/Separation /Spot /DeviceGray << /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>] "
                 b"/CS2 [/Pattern /DeviceRGB] >> /Pattern << /P0 5 0 R >> >>")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", content)),
        (5, stream(b"/PatternType 1 /PaintType 2 /TilingType 1 /BBox [0 0 10 10] /XStep 10 /YStep 10 /Resources << >>",
                   b"0 0 10 5 re f")),
    ], binary=True)


def gen_default_colorspaces() -> bytes:
    """8.6.5.6 default colour spaces. The page's ColorSpace resources have DefaultRGB = CalRGB (D50 white, gamma 1, the sRGB
    primaries adapted to D50) and DefaultGray = CalGray (D50, gamma 1), so a remapped 0.5 is linear and shows as sRGB 188, a
    device 0.5 as 128. Reading order: (1) 0.5 0.5 0.5 rg rectangle; (2) 0.5 g rectangle; (3) the Form XObject Fm0, whose own
    Resources have DefaultRGB = CalRGB (D65, gamma 2.2, sRGB primaries), painting 0.5 0.5 0.5 rg (inside it its DefaultRGB
    applies, found at paint time: 128); (4) Im0, a 2 x 1 image in [/Indexed /DeviceRGB 1 <FF0000 808080>] (the base DeviceRGB
    remapped to the page's DefaultRGB), pixels 0 and 1."""
    d50 = b"/WhitePoint [0.9642 1 0.8249]"
    d50_matrix = b"/Matrix [0.4361 0.2225 0.0139 0.3851 0.7169 0.0971 0.1431 0.0606 0.7141]"
    content = (b"0.5 0.5 0.5 rg 40 640 100 100 re f\n"
               b"0.5 g 180 640 100 100 re f\n"
               b"q 1 0 0 1 320 640 cm /Fm0 Do Q\n"
               b"q 100 0 0 100 460 640 cm /Im0 Do Q\n")
    resources = (b"<< /ColorSpace << /DefaultRGB [/CalRGB << " + d50 + b" " + d50_matrix + b" >>] "
                 b"/DefaultGray [/CalGray << " + d50 + b" >>] >> /XObject << /Fm0 5 0 R /Im0 6 0 R >> >>")
    form_resources = b"<< /ColorSpace << /DefaultRGB [/CalRGB << " + D65 + b" /Gamma [2.2 2.2 2.2] " + SRGB_MATRIX + b" >>] >> >>"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", content)),
        (5, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources " + form_resources,
                   b"0.5 0.5 0.5 rg 0 0 100 100 re f")),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 1 /BitsPerComponent 8 "
                   b"/ColorSpace [/Indexed /DeviceRGB 1 <FF0000 808080>]", b"\x00\x01")),
    ], binary=True)


def gen_separation_special() -> bytes:
    """8.6.6.4 and 8.6.6.5 special colourant names, one rectangle each at tint 0.5 over a light gray (0.8) band: CS0 Separation
    /All (every colourant; on an RGB device 1 - tint on every component, a 50% gray); CS1 Separation /None (paints nothing, the
    band shows through); CS2 DeviceN [/None /None] (never paints). The tint transforms, which would paint white, are ignored."""
    tint = b"<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [1] /N 1 >>"
    content = (b"0.8 g 0 600 612 160 re f\n"
               + colour_rects([(b"CS0", b"0.5 scn"), (b"CS1", b"0.5 scn"), (b"CS2", b"0.5 0.5 scn")]))
    resources = (b"<< /ColorSpace << /CS0 [/Separation /All /DeviceGray " + tint + b"] /CS1 [/Separation /None /DeviceGray "
                 + tint + b"] /CS2 [/DeviceN [/None /None] /DeviceGray 5 0 R] >> >>")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", content)),
        (5, stream(b"/FunctionType 4 /Domain [0 1 0 1] /Range [0 1]", b"{pop pop 1}")),
    ])

def icc_mluc(text: str) -> bytes:
    """ICC.1:2022 10.15 multiLocalizedUnicodeType (version 4 profiles): one en-US record, UTF-16BE."""
    data = text.encode("utf-16-be")
    return b"mluc" + b"\x00" * 4 + struct.pack(">II", 1, 12) + b"enUS" + struct.pack(">II", len(data), 28) + data


def icc_para(function_type: int, *params: float) -> bytes:
    """ICC.1:2022 10.18 parametricCurveType: function type 0 to 4 (Table 68) and its parameters g a b c d e f."""
    assert len(params) == (1, 3, 4, 5, 7)[function_type]
    return b"para" + b"\x00" * 4 + struct.pack(">HH", function_type, 0) + b"".join(s15f16(p) for p in params)


def icc_sampled(values: list[float]) -> bytes:
    """ICC.1:2022 10.6 curveType with n > 1 entries: a sampled curve, uInt16Number values 0..65535, linear in between."""
    return b"curv" + b"\x00" * 4 + struct.pack(">I", len(values)) + b"".join(struct.pack(">H", round(v * 65535)) for v in values)


ICC_IDENTITY = b"curv" + b"\x00" * 8
"""ICC.1:2022 10.6 curveType with no entries: the identity."""

ICC_V4 = bytes([4, 0x40])

ICC_MATRIX_PROFILES: dict[str, bytes] = {}
"""Filled lazily by icc_matrix_profiles(): the four profiles of icc-rgb-matrix.pdf by resource name (tools/IccReference reads them)."""

ICC_MATRIX_SAMPLES = {
    "rgb": [(0, 0, 0), (1, 1, 1), (1, 0, 0), (0, 1, 0), (0, 0, 1), (0.5, 0.5, 0.5), (0.25, 0.6, 0.9), (0.03, 0.04, 0.02)],
    "gray": [(0,), (0.02,), (0.03,), (0.25,), (0.5,), (0.75,), (1,)],
}
"""The colours icc-rgb-matrix.pdf paints in each space: one row of 50 x 50 squares per space."""


def icc_matrix_profiles() -> dict[str, bytes]:
    """The profiles of icc-rgb-matrix.pdf (ICC.1:2022 8.4.3 display matrix/TRC, 8.4.4 monochrome display, Annex F.2-F.3):
    CS0 v4.4 RGB, Adobe RGB (1998) primaries adapted to D50, parametric curves of types 0 (g 1.8), 1 (g 2.2, a 1.05, b -0.05) and
    2 (g 2, a 0.9, b 0.05, c 0.03); CS1 v2.1 RGB, the sRGB primaries adapted to D50, a sampled 33-entry curve (x^2.2), a
    one-entry gamma curve (u8Fixed8 1.8) and the identity (no entries); CS2 v4.4 GRAY, parametric type 3 (the sRGB curve,
    IEC 61966-2-1); CS3 v4.4 GRAY, parametric type 4 (g 2.6, a 0.94, b 0.05, c 0.08, d 0.06, e 0.005, f 0.001)."""
    if not ICC_MATRIX_PROFILES:
        d50 = icc_xyz(0.9642, 1.0, 0.8249)
        ICC_MATRIX_PROFILES["CS0"] = icc_profile(b"mntr", b"RGB ", [
            (b"desc", icc_mluc("Broadside RGB parametric")), (b"cprt", icc_mluc("No copyright, use freely")), (b"wtpt", d50),
            (b"rXYZ", icc_xyz(0.6097, 0.3111, 0.0195)), (b"gXYZ", icc_xyz(0.2053, 0.6257, 0.0609)),
            (b"bXYZ", icc_xyz(0.1492, 0.0632, 0.7446)),
            (b"rTRC", icc_para(0, 1.8)), (b"gTRC", icc_para(1, 2.2, 1.05, -0.05)), (b"bTRC", icc_para(2, 2.0, 0.9, 0.05, 0.03)),
        ], ICC_V4)
        ICC_MATRIX_PROFILES["CS1"] = icc_profile(b"mntr", b"RGB ", [
            (b"desc", icc_desc(b"Broadside RGB sampled")), (b"cprt", ICC_COPYRIGHT), (b"wtpt", d50),
            (b"rXYZ", icc_xyz(0.4361, 0.2225, 0.0139)), (b"gXYZ", icc_xyz(0.3851, 0.7169, 0.0971)),
            (b"bXYZ", icc_xyz(0.1431, 0.0606, 0.7141)),
            (b"rTRC", icc_sampled([(i / 32) ** 2.2 for i in range(33)])), (b"gTRC", icc_gamma(1.8)), (b"bTRC", ICC_IDENTITY),
        ])
        ICC_MATRIX_PROFILES["CS2"] = icc_profile(b"mntr", b"GRAY", [
            (b"desc", icc_mluc("Broadside gray sRGB curve")), (b"cprt", icc_mluc("No copyright, use freely")), (b"wtpt", d50),
            (b"kTRC", icc_para(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045)),
        ], ICC_V4)
        ICC_MATRIX_PROFILES["CS3"] = icc_profile(b"mntr", b"GRAY", [
            (b"desc", icc_mluc("Broadside gray type 4")), (b"cprt", icc_mluc("No copyright, use freely")), (b"wtpt", d50),
            (b"kTRC", icc_para(4, 2.6, 0.94, 0.05, 0.08, 0.06, 0.005, 0.001)),
        ], ICC_V4)
    return ICC_MATRIX_PROFILES


def gen_icc_rgb_matrix() -> bytes:
    """8.6.5.5 ICCBased spaces with matrix/TRC profiles (ICC.1:2022 10.6 curveType, 10.18 parametricCurveType, 10.31 XYZType,
    Annex F.2 and F.3), the four of icc_matrix_profiles(), N 3, 3, 1, 1 and no Alternate. One row of 50 x 50 squares per space,
    top to bottom CS0 to CS3, painting ICC_MATRIX_SAMPLES left to right (rgb for CS0 and CS1, gray for CS2 and CS3)."""
    profiles = icc_matrix_profiles()
    content = b""
    for row, name in enumerate(profiles):
        samples = ICC_MATRIX_SAMPLES["rgb" if row < 2 else "gray"]
        for column, sample in enumerate(samples):
            values = b" ".join(b"%g" % v for v in sample)
            content += b"/%s cs %s scn %d %d 50 50 re f\n" % (name.encode(), values, 40 + 65 * column, 680 - 80 * row)
    resources = b"<< /ColorSpace << /CS0 [/ICCBased 5 0 R] /CS1 [/ICCBased 6 0 R] /CS2 [/ICCBased 7 0 R] /CS3 [/ICCBased 8 0 R] >> >>"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", content)),
        (5, stream(b"/N 3", profiles["CS0"])),
        (6, stream(b"/N 3", profiles["CS1"])),
        (7, stream(b"/N 1", profiles["CS2"])),
        (8, stream(b"/N 1", profiles["CS3"])),
    ], binary=True)


def icc_curves(curves: list[bytes]) -> bytes:
    """A set of embedded curveType or parametricCurveType tags stored one after another, each padded to 4 bytes (10.12.2)."""
    return b"".join(c + b"\x00" * (-len(c) % 4) for c in curves)


def icc_grid_values(grids: list[int], function) -> list[float]:
    """CLUT samples of function(normalized inputs) -> normalized outputs, the first input varying least rapidly (10.10)."""
    values: list[float] = []

    def walk(prefix: list[float], depth: int) -> None:
        if depth == len(grids):
            values.extend(min(max(v, 0.0), 1.0) for v in function(*prefix))
            return
        for i in range(grids[depth]):
            walk(prefix + [i / (grids[depth] - 1)], depth + 1)
    walk([], 0)
    return values


def icc_u16(values: list[float]) -> bytes:
    return b"".join(struct.pack(">H", round(min(max(v, 0.0), 1.0) * 65535)) for v in values)


def icc_u8(values: list[float]) -> bytes:
    return bytes(round(min(max(v, 0.0), 1.0) * 255) for v in values)


ICC_IDENTITY_MATRIX = b"".join(s15f16(v) for v in (1, 0, 0, 0, 1, 0, 0, 0, 1))


def icc_lut16(grid: int, function, in_tables: list[list[float]], out_tables: list[list[float]]) -> bytes:
    """ICC.1:2022 10.10 lut16Type ('mft2', Table 40): identity matrix, input tables, a CLUT of `grid` points per side holding
    function(normalized inputs), output tables; all uInt16Number."""
    values = icc_grid_values([grid] * len(in_tables), function)
    return (b"mft2" + b"\x00" * 4 + bytes([len(in_tables), len(out_tables), grid, 0]) + ICC_IDENTITY_MATRIX
            + struct.pack(">HH", len(in_tables[0]), len(out_tables[0]))
            + b"".join(icc_u16(t) for t in in_tables) + icc_u16(values) + b"".join(icc_u16(t) for t in out_tables))


def icc_lut8(grid: int, function, in_tables: list[list[float]], out_tables: list[list[float]]) -> bytes:
    """ICC.1:2022 10.11 lut8Type ('mft1', Table 44): identity matrix, 256-entry input tables, the CLUT, 256-entry output tables."""
    values = icc_grid_values([grid] * len(in_tables), function)
    return (b"mft1" + b"\x00" * 4 + bytes([len(in_tables), len(out_tables), grid, 0]) + ICC_IDENTITY_MATRIX
            + b"".join(icc_u8(t) for t in in_tables) + icc_u8(values) + b"".join(icc_u8(t) for t in out_tables))


def icc_clut(grids: list[int], precision: int, function) -> bytes:
    """ICC.1:2022 10.12.3 / 10.13.5 CLUT (Tables 46 and 48): 16 grid-point counts, the precision (1 or 2 bytes), the samples."""
    values = icc_grid_values(grids, function)
    data = icc_u8(values) if precision == 1 else icc_u16(values)
    return bytes(grids + [0] * (16 - len(grids))) + bytes([precision, 0, 0, 0]) + data


def icc_mab(signature: bytes, inputs: int, outputs: int, b: list[bytes], matrix: list[float] | None = None,
            m: list[bytes] | None = None, clut: bytes | None = None, a: list[bytes] | None = None) -> bytes:
    """ICC.1:2022 10.12 lutAToBType ('mAB ', Table 45) or 10.13 lutBToAType ('mBA ', Table 47): the 32-byte header with the five
    offsets, then the elements in the order the tag stores them (B curves, matrix, M curves, CLUT, A curves), 4-byte aligned;
    a missing element has offset 0. The matrix is 12 s15Fixed16Numbers e1 to e12 (Equations 16 to 19)."""
    elements = [icc_curves(b), b"".join(s15f16(v) for v in matrix) if matrix else None,
                icc_curves(m) if m else None, clut, icc_curves(a) if a else None]
    body = b""
    offsets = []
    for element in elements:
        if element is None:
            offsets.append(0)
            continue
        offsets.append(32 + len(body))
        body += element + b"\x00" * (-len(element) % 4)
    return signature + b"\x00" * 4 + bytes([inputs, outputs, 0, 0]) + struct.pack(">5I", *offsets) + body


ICC_D50 = (0.9642, 1.0, 0.8249)
ICC_SRGB_D50 = ((0.4361, 0.3851, 0.1431), (0.2225, 0.7169, 0.0606), (0.0139, 0.0971, 0.7141))
"""Rows X, Y, Z of the sRGB primaries adapted to D50 (columns red, green, blue)."""


def icc_lab(xyz: tuple[float, float, float]) -> tuple[float, float, float]:
    """CIE 1976 L*a*b* of an XYZ colour relative to the D50 PCS white (ICC.1:2022 Annex A)."""
    def f(t: float) -> float:
        return t ** (1 / 3) if t > (6 / 29) ** 3 else t / (3 * (6 / 29) ** 2) + 4 / 29
    fx, fy, fz = (f(v / w) for v, w in zip(xyz, ICC_D50))
    return 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz)


def icc_rgb_xyz(r: float, g: float, b: float) -> tuple[float, float, float]:
    return tuple(row[0] * r + row[1] * g + row[2] * b for row in ICC_SRGB_D50)


def icc_ink(c: float, m: float, y: float, k: float, paper: float, density: float) -> tuple[float, float, float]:
    """A made-up subtractive press: the reflectance of each primary through the inks' unwanted absorptions, as Lab."""
    keep = 1 - density * k
    red = paper * (1 - 0.92 * c) * (1 - 0.12 * m) * (1 - 0.03 * y) * keep
    green = paper * (1 - 0.25 * c) * (1 - 0.9 * m) * (1 - 0.08 * y) * keep
    blue = paper * (1 - 0.1 * c) * (1 - 0.3 * m) * (1 - 0.9 * y) * keep
    return icc_lab(icc_rgb_xyz(red, green, blue))


def icc_lab_v4(lab: tuple[float, float, float]) -> tuple[float, float, float]:
    """6.3.4.2 Tables 12 and 13: PCSLAB normalized for 8-bit and 16-bit encodings (and lut8Type, lutAToBType, lutBToAType)."""
    return lab[0] / 100, (lab[1] + 128) / 255, (lab[2] + 128) / 255


def icc_lab_legacy(lab: tuple[float, float, float]) -> tuple[float, float, float]:
    """10.10 Tables 42 and 43: the legacy 16-bit PCSLAB encoding of lut16Type, normalized (FF00h is L* 100, a* 127)."""
    return lab[0] / 100 * 65280 / 65535, (lab[1] + 128) * 256 / 65535, (lab[2] + 128) * 256 / 65535


def icc_cmyk_from_lab(lab: tuple[float, float, float]) -> tuple[float, float, float, float]:
    """A smooth made-up separation for the BToA tags: gray component to black, a* and b* to the chromatic inks."""
    darkness = min(max(1 - lab[0] / 100, 0.0), 1.0)
    k = 0.7 * darkness ** 2
    c = 0.85 * darkness + max(-lab[1], 0) / 200 + max(-lab[2], 0) / 400
    m = 0.8 * darkness + max(lab[1], 0) / 180
    y = 0.8 * darkness + max(lab[2], 0) / 160
    return tuple(min(max(v, 0.0), 1.0) for v in (c * (1 - k), m * (1 - k), y * (1 - k), k))


def icc_identity_table(entries: int) -> list[float]:
    return [i / (entries - 1) for i in range(entries)]


ICC_LUT_PROFILES: dict[str, bytes] = {}
"""Filled lazily by icc_lut_profiles(): the five profiles of icc-lut.pdf by resource name (tools/IccReference reads them)."""

ICC_LUT_SAMPLES = {
    "cmyk": [(0, 0, 0, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1), (0.2, 0.4, 0.6, 0.1), (0.5, 0.5, 0.5, 0.5),
             (0.85, 0.15, 0.6, 0.3)],
    "rgb": [(0, 0, 0), (1, 1, 1), (1, 0, 0), (0, 1, 0), (0, 0, 1), (0.5, 0.5, 0.5), (0.25, 0.6, 0.9), (0.9, 0.35, 0.05)],
    "gray": [(0,), (0.1,), (0.25,), (0.5,), (0.75,), (1,)],
}
"""The colours icc-lut.pdf paints in each space: one row of 50 x 50 squares per space."""

ICC_LUT_KINDS = {"CS0": "cmyk", "CS1": "cmyk", "CS2": "rgb", "CS3": "rgb", "CS4": "gray"}


def icc_lut_profiles() -> dict[str, bytes]:
    """The profiles of icc-lut.pdf (ICC.1:2022 8.5.2 output, 8.4.2 input, 8.4.3 display profiles built on lookup tables; 10.10 to
    10.13, 10.22; 8.10.2 precedence):
    CS0 v2.1 'prtr' CMYK, PCS Lab: A2B0 lut16Type (256-entry input tables x^1.05, 9-point CLUT, 2-entry output tables, legacy
    PCSLAB) and B2A0 lut16Type (Lab to CMYK, 9-point CLUT, 256-entry output tables).
    CS1 v4.4 'prtr' CMYK, PCS Lab, wtpt (0.93, 0.96, 0.78): A2B0 lutAToBType (perceptual: A curves para type 0 g 1.1, 8-bit 7-point
    CLUT of a lighter press, identity B curves) and A2B1 lutAToBType (colorimetric: identity A curves, 16-bit 9-point CLUT,
    B curves para type 0 g 1), and B2A1 lutBToAType (identity B curves, 16-bit 11-point CLUT, A curves para type 0 g 0.95).
    CS2 v2.1 'scnr' RGB, PCS Lab: A2B0 lut8Type (input tables x^0.95, 9-point CLUT of the D50 sRGB primaries with gamma 2.2,
    identity output tables).
    CS3 v4.4 'mntr' RGB, PCS XYZ: A2B0 lutAToBType with every element (A para g 2.2, 5-point 16-bit CLUT with cross-talk, M para
    g 1.2, the D50 sRGB matrix in u1Fixed15 units with offsets, identity B), B2A0 lutBToAType (B identity, the inverse matrix, M
    para g 1/1.2, 2-point identity CLUT, A para g 1/2.2), and also matrix/TRC tags (other primaries, gamma 1) that 8.10.2 says
    the A2B0 tag overrides, and a chad (s15Fixed16ArrayType, the Bradford D65-to-D50 matrix).
    CS4 v4.4 'mntr' GRAY, PCS Lab: A2B0 lutAToBType (a 5-entry sampled A curve, a 6-point one-input CLUT, identity B curves)."""
    if ICC_LUT_PROFILES:
        return ICC_LUT_PROFILES

    def press(paper: float, density: float, encode):
        return lambda c, m, y, k: encode(icc_ink(c, m, y, k, paper, density))

    def separation(decode):
        def function(*pcs: float) -> tuple[float, ...]:
            return icc_cmyk_from_lab(decode(pcs))
        return function

    def from_legacy(v):
        return v[0] * 65535 / 65280 * 100, v[1] * 65535 / 256 - 128, v[2] * 65535 / 256 - 128

    def from_v4(v):
        return v[0] * 100, v[1] * 255 - 128, v[2] * 255 - 128

    curve_105 = [(i / 255) ** 1.05 for i in range(256)]
    ICC_LUT_PROFILES["CS0"] = icc_profile(b"prtr", b"CMYK", [
        (b"desc", icc_desc(b"Broadside CMYK lut16")), (b"cprt", ICC_COPYRIGHT), (b"wtpt", icc_xyz(*ICC_D50)),
        (b"A2B0", icc_lut16(9, press(1.0, 0.85, icc_lab_legacy), [curve_105] * 4, [icc_identity_table(2)] * 3)),
        (b"B2A0", icc_lut16(9, separation(from_legacy), [icc_identity_table(2)] * 3, [icc_identity_table(256)] * 4)),
    ], pcs=b"Lab ")
    ICC_LUT_PROFILES["CS1"] = icc_profile(b"prtr", b"CMYK", [
        (b"desc", icc_mluc("Broadside CMYK lutAToB")), (b"cprt", icc_mluc("No copyright, use freely")),
        (b"wtpt", icc_xyz(0.93, 0.96, 0.78)),
        (b"A2B0", icc_mab(b"mAB ", 4, 3, [ICC_IDENTITY] * 3, clut=icc_clut([7] * 4, 1, press(1.0, 0.7, icc_lab_v4)),
                          a=[icc_para(0, 1.1)] * 4)),
        (b"A2B1", icc_mab(b"mAB ", 4, 3, [icc_para(0, 1.0)] * 3, clut=icc_clut([9] * 4, 2, press(0.97, 0.9, icc_lab_v4)),
                          a=[ICC_IDENTITY] * 4)),
        (b"B2A1", icc_mab(b"mBA ", 3, 4, [ICC_IDENTITY] * 3, clut=icc_clut([11] * 3, 2, separation(from_v4)),
                          a=[icc_para(0, 0.95)] * 4)),
    ], ICC_V4, pcs=b"Lab ")

    def scanner(r, g, b):
        return icc_lab_v4(icc_lab(icc_rgb_xyz(r ** 2.2, g ** 2.2, b ** 2.2)))
    curve_095 = [(i / 255) ** 0.95 for i in range(256)]
    ICC_LUT_PROFILES["CS2"] = icc_profile(b"scnr", b"RGB ", [
        (b"desc", icc_desc(b"Broadside RGB lut8")), (b"cprt", ICC_COPYRIGHT), (b"wtpt", icc_xyz(*ICC_D50)),
        (b"A2B0", icc_lut8(9, scanner, [curve_095] * 3, [icc_identity_table(256)] * 3)),
    ], pcs=b"Lab ")

    xyz_unit = 32768 / 65535  # u1Fixed15Number (6.3.4.2 Table 11): 1.0 is 8000h
    forward = [[v * xyz_unit for v in row] for row in ICC_SRGB_D50]
    offsets = [0.002, 0.001, 0.003]
    det = (forward[0][0] * (forward[1][1] * forward[2][2] - forward[1][2] * forward[2][1])
           - forward[0][1] * (forward[1][0] * forward[2][2] - forward[1][2] * forward[2][0])
           + forward[0][2] * (forward[1][0] * forward[2][1] - forward[1][1] * forward[2][0]))
    inverse = [[(forward[(c + 1) % 3][(r + 1) % 3] * forward[(c + 2) % 3][(r + 2) % 3]
                 - forward[(c + 1) % 3][(r + 2) % 3] * forward[(c + 2) % 3][(r + 1) % 3]) / det for c in range(3)] for r in range(3)]

    def crosstalk(r, g, b):
        return 0.9 * r + 0.1 * g * r, 0.05 * r + 0.9 * g + 0.05 * b, 0.1 * g + 0.9 * b * (0.9 + 0.1 * b)
    ICC_LUT_PROFILES["CS3"] = icc_profile(b"mntr", b"RGB ", [
        (b"desc", icc_mluc("Broadside RGB lutAToB")), (b"cprt", icc_mluc("No copyright, use freely")),
        (b"wtpt", icc_xyz(*ICC_D50)),
        (b"chad", b"sf32" + b"\x00" * 4 + b"".join(s15f16(v) for v in (1.0478, 0.0229, -0.0501, 0.0295, 0.9905, -0.0171,
                                                                         -0.0092, 0.0151, 0.7519))),
        (b"rXYZ", icc_xyz(0.6097, 0.3111, 0.0195)), (b"gXYZ", icc_xyz(0.2053, 0.6257, 0.0609)),
        (b"bXYZ", icc_xyz(0.1492, 0.0632, 0.7446)),
        (b"rTRC", ICC_IDENTITY), (b"gTRC", ICC_IDENTITY), (b"bTRC", ICC_IDENTITY),
        (b"A2B0", icc_mab(b"mAB ", 3, 3, [ICC_IDENTITY] * 3,
                          matrix=[v for row in forward for v in row] + offsets, m=[icc_para(0, 1.2)] * 3,
                          clut=icc_clut([5] * 3, 2, crosstalk), a=[icc_para(0, 2.2)] * 3)),
        (b"B2A0", icc_mab(b"mBA ", 3, 3, [ICC_IDENTITY] * 3,
                          matrix=[v for row in inverse for v in row] + [0, 0, 0], m=[icc_para(0, 1 / 1.2)] * 3,
                          clut=icc_clut([2] * 3, 2, lambda r, g, b: (r, g, b)), a=[icc_para(0, 1 / 2.2)] * 3)),
    ], ICC_V4)

    ICC_LUT_PROFILES["CS4"] = icc_profile(b"mntr", b"GRAY", [
        (b"desc", icc_mluc("Broadside gray lutAToB")), (b"cprt", icc_mluc("No copyright, use freely")),
        (b"wtpt", icc_xyz(*ICC_D50)),
        (b"A2B0", icc_mab(b"mAB ", 1, 3, [ICC_IDENTITY] * 3, clut=icc_clut([6], 2,
                          lambda x: icc_lab_v4((100 * x ** 0.8, 0.0, 6 * (1 - x)))),
                          a=[icc_sampled([0, 0.2, 0.45, 0.72, 1])])),
    ], ICC_V4, pcs=b"Lab ")
    return ICC_LUT_PROFILES


def gen_icc_lut() -> bytes:
    """8.6.5.5 ICCBased spaces with lookup-table profiles (ICC.1:2022 10.10 lut16Type, 10.11 lut8Type, 10.12 lutAToBType,
    10.13 lutBToAType, 10.22 s15Fixed16ArrayType; 8.10.2 tag precedence), the five of icc_lut_profiles(), N 4, 4, 3, 3, 1 with
    no Alternate. One row of 50 x 50 squares per space, top to bottom CS0 to CS4, painting ICC_LUT_SAMPLES left to right."""
    profiles = icc_lut_profiles()
    content = b""
    for row, name in enumerate(profiles):
        for column, sample in enumerate(ICC_LUT_SAMPLES[ICC_LUT_KINDS[name]]):
            values = b" ".join(b"%g" % v for v in sample)
            content += b"/%s cs %s scn %d %d 50 50 re f\n" % (name.encode(), values, 40 + 65 * column, 680 - 80 * row)
    resources = (b"<< /ColorSpace << /CS0 [/ICCBased 5 0 R] /CS1 [/ICCBased 6 0 R] /CS2 [/ICCBased 7 0 R] "
                 b"/CS3 [/ICCBased 8 0 R] /CS4 [/ICCBased 9 0 R] >> >>")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", content)),
        (5, stream(b"/N 4", profiles["CS0"])),
        (6, stream(b"/N 4", profiles["CS1"])),
        (7, stream(b"/N 3", profiles["CS2"])),
        (8, stream(b"/N 3", profiles["CS3"])),
        (9, stream(b"/N 1", profiles["CS4"])),
    ], binary=True)


def icc_press_profile(name: str, paper: float, density: float, saturation: float | None = None,
                      perceptual: tuple[float, float] | None = None, white: tuple[float, float, float] = ICC_D50) -> bytes:
    """A version 2.1 'prtr' CMYK output profile of the made-up press icc_ink(paper, density), PCS Lab, lut16Type throughout
    (ICC.1:2022 8.5.2, 10.10): A2B1 and B2A1 the press itself; A2B0 and B2A0 a perceptual rendering (another paper and density,
    the same press when not given); A2B2 (only when `saturation` is given) the press with a* and b* scaled by it. 9-point CLUTs,
    identity input and output tables except 256-entry output tables on the BToA side."""
    def legacy(lab):
        return icc_lab_legacy(lab)

    def press(p: float, d: float, chroma: float = 1.0):
        def function(c, m, y, k):
            lab = icc_ink(c, m, y, k, p, d)
            return legacy((lab[0], lab[1] * chroma, lab[2] * chroma))
        return function

    def from_legacy(v):
        return v[0] * 65535 / 65280 * 100, v[1] * 65535 / 256 - 128, v[2] * 65535 / 256 - 128

    def separation(*pcs: float) -> tuple[float, ...]:
        return icc_cmyk_from_lab(from_legacy(pcs))

    in4 = [icc_identity_table(2)] * 4
    out3 = [icc_identity_table(2)] * 3
    in3 = [icc_identity_table(2)] * 3
    out4 = [icc_identity_table(256)] * 4
    p_paper, p_density = perceptual or (paper, density)
    tags = [
        (b"desc", icc_desc(name.encode())), (b"cprt", ICC_COPYRIGHT), (b"wtpt", icc_xyz(*white)),
        (b"A2B0", icc_lut16(9, press(p_paper, p_density), in4, out3)),
        (b"A2B1", icc_lut16(9, press(paper, density), in4, out3)),
        (b"B2A0", icc_lut16(9, separation, in3, out4)),
        (b"B2A1", icc_lut16(9, separation, in3, out4)),
    ]
    if saturation is not None:
        tags.append((b"A2B2", icc_lut16(9, press(paper, density, saturation), in4, out3)))
    return icc_profile(b"prtr", b"CMYK", tags, pcs=b"Lab ")


OUTPUT_INTENT_PROFILES: dict[str, bytes] = {}
"""Filled lazily by output_intent_profiles(): the catalog's and the page's output intent profiles of output-intent-cmyk.pdf."""

OUTPUT_INTENT_SAMPLES = [(0, 0, 0, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1), (0.2, 0.4, 0.6, 0.1),
                         (0.6, 0.4, 0.4, 1.0)]
"""The DeviceCMYK colours output-intent-cmyk.pdf paints on each page, left to right."""


def output_intent_profiles() -> dict[str, bytes]:
    """The output intent profiles of output-intent-cmyk.pdf (icc_press_profile): "catalog", a dense press on white paper, and
    "page", a lighter press on a warmer paper with a separate perceptual rendering."""
    if not OUTPUT_INTENT_PROFILES:
        OUTPUT_INTENT_PROFILES["catalog"] = icc_press_profile("Broadside made-up press", 1.0, 0.9)
        OUTPUT_INTENT_PROFILES["page"] = icc_press_profile("Broadside made-up newsprint", 0.92, 0.65, perceptual=(0.95, 0.75),
                                                           white=(0.90, 0.93, 0.74))
    return OUTPUT_INTENT_PROFILES


def gen_output_intent_cmyk() -> bytes:
    """14.11.5 output intents (Table 401): the catalog's OutputIntents holds one GTS_PDFX output intent dictionary (indirect) whose
    DestOutputProfile is a CMYK output profile (output_intent_profiles()["catalog"]); page 2 has its own OutputIntents (PDF 2.0,
    7.7.3.3 Table 31) with a direct dictionary and another profile, which takes precedence for that page. Both pages paint
    OUTPUT_INTENT_SAMPLES in DeviceCMYK (one row of 50 x 50 squares), then a DeviceRGB and a DeviceGray square below, which a CMYK
    output intent does not characterise."""
    profiles = output_intent_profiles()
    identifier = file_id("output-intent-cmyk").hex().encode()
    content = b""
    for column, sample in enumerate(OUTPUT_INTENT_SAMPLES):
        content += b"%s k %d 680 50 50 re f\n" % (b" ".join(b"%g" % v for v in sample), 40 + 65 * column)
    content += b"0.9 0.2 0.1 rg 40 600 50 50 re f\n0.4 g 105 600 50 50 re f\n"
    intent = (b"/Type /OutputIntent /S /GTS_PDFX /OutputCondition (Broadside made-up press) /OutputConditionIdentifier (Custom) "
              b"/RegistryName (http://www.color.org) /Info (A made-up CMYK press for tests)")
    page_intent = (b"<< /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier (Custom) /Info (A made-up newsprint press) "
                   b"/DestOutputProfile 8 0 R >>")
    return simple_file([
        (1, catalog(b" /OutputIntents [6 0 R]")),
        (2, pages([3, 4])),
        (3, page(contents=5)),
        (4, page(contents=5, extra=b" /OutputIntents [" + page_intent + b"]")),
        (5, stream(b"", content)),
        (6, b"<< " + intent + b" /DestOutputProfile 7 0 R >>"),
        (7, stream(b"/N 4", profiles["catalog"])),
        (8, stream(b"/N 4", profiles["page"])),
    ], version="2.0", binary=True, trailer_extra=b" /ID [<%s> <%s>]" % (identifier, identifier))


RENDERING_INTENT_PROFILE: list[bytes] = []
"""Filled lazily by rendering_intent_profile(): the CMYK profile of rendering-intents.pdf."""

RENDERING_INTENT_COLORS = {"bright": (0.2, 0.6, 0.8, 0.0), "dark": (0.6, 0.4, 0.4, 1.0)}
"""The two colours rendering-intents.pdf paints; both are exact in 8-bit image samples."""

RENDERING_INTENT_SQUARES = [
    ("bright", "RelativeColorimetric", b"", "the initial intent"),
    ("bright", "Perceptual", b"/Perceptual ri ", "ri"),
    ("bright", "Saturation", b"/Saturation ri ", "ri"),
    ("bright", "AbsoluteColorimetric", b"/AbsoluteColorimetric ri ", "ri"),
    ("bright", "Saturation", b"/GS0 gs ", "the ExtGState RI"),
    ("bright", "Perceptual", b"/GS0 gs ", "the image Intent over the ExtGState RI"),
    ("dark", "RelativeColorimetric", b"/GS1 gs ", "UseBlackPtComp OFF"),
    ("dark", "RelativeColorimetric", b"/GS2 gs ", "UseBlackPtComp ON"),
    ("dark", "RelativeColorimetric", b"", "UseBlackPtComp Default"),
]
"""The squares of rendering-intents.pdf, left to right, six on the first row and three on the second: colour, the intent in
effect, the operators that set it, and what they exercise. The sixth square is an image XObject; the others are filled paths."""


def rendering_intent_profile() -> bytes:
    """The profile of rendering-intents.pdf (icc_press_profile): a dense press on a bluish-white paper (wtpt 0.93 0.97 0.86)
    whose four intents give different colours: A2B0 a lighter perceptual rendering, A2B1 the press, A2B2 the press with chroma
    raised by 1.4, and ICC-absolute colorimetry through the media white point; its black is far from L* 0."""
    if not RENDERING_INTENT_PROFILE:
        RENDERING_INTENT_PROFILE.append(icc_press_profile("Broadside four intents", 0.97, 0.8, saturation=1.4,
                                                          perceptual=(1.0, 0.6), white=(0.93, 0.97, 0.86)))
    return RENDERING_INTENT_PROFILE[0]


def gen_rendering_intents() -> bytes:
    """8.6.5.8 rendering intents (Table 69) set by ri (8.4.4), the ExtGState RI entry (8.4.5 Table 57) and an image's Intent entry
    (8.9.5 Table 87), and 8.6.5.9 UseBlackPtComp (Table 57, PDF 2.0) OFF, ON and absent, all on colours of one ICCBased CMYK space
    (rendering_intent_profile(), N 4) whose intents differ. RENDERING_INTENT_SQUARES lists the 70 x 70 squares; each is
    painted inside q ... Q so its intent does not carry over."""
    content = b""
    for index, (color, _, operators, _) in enumerate(RENDERING_INTENT_SQUARES):
        x = 40 + 85 * (index % 6)
        y = 650 - 100 * (index // 6)
        if index == 5:
            content += b"q %s%d 0 0 70 %d %d cm /Im0 Do Q\n" % (operators, 70, x, y)
            continue
        values = b" ".join(b"%g" % v for v in RENDERING_INTENT_COLORS[color])
        content += b"q %s/CS0 cs %s scn %d %d 70 70 re f Q\n" % (operators, values, x, y)
    image = bytes(round(v * 255) for v in RENDERING_INTENT_COLORS["bright"]) * 4
    identifier = file_id("rendering-intents").hex().encode()
    resources = (b"<< /ColorSpace << /CS0 [/ICCBased 5 0 R] >> /XObject << /Im0 6 0 R >> /ExtGState << "
                 b"/GS0 << /Type /ExtGState /RI /Saturation >> /GS1 << /Type /ExtGState /UseBlackPtComp /OFF >> "
                 b"/GS2 << /Type /ExtGState /UseBlackPtComp /ON >> >> >>")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", content)),
        (5, stream(b"/N 4", rendering_intent_profile())),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace [/ICCBased 5 0 R] "
                   b"/Intent /Perceptual", image)),
    ], version="2.0", binary=True, trailer_extra=b" /ID [<%s> <%s>]" % (identifier, identifier))

# ---------------------------------------------------------------------------
# Shadings and patterns (clause 8.7)
# ---------------------------------------------------------------------------

class BitWriter:
    """Packs unsigned fields most significant bit first (8.7.4.5.5: mesh data is a bit stream)."""

    def __init__(self) -> None:
        self.bits: list[int] = []

    def write(self, value: int, width: int) -> None:
        assert 0 <= value < (1 << width), (value, width)
        for i in range(width - 1, -1, -1):
            self.bits.append((value >> i) & 1)

    def align(self) -> None:
        while len(self.bits) % 8:
            self.bits.append(0)

    def data(self) -> bytes:
        self.align()
        return bytes(int("".join(map(str, self.bits[i:i + 8])), 2) for i in range(0, len(self.bits), 8))


def mesh_raw(value: float, low: float, high: float, bits: int) -> int:
    """The inverse of the 8.9.5.2 Decode formula: the raw field that decodes to ``value``."""
    return round((value - low) * ((1 << bits) - 1) / (high - low))


def shading_page(shading: bytes, clip: bytes = b"0 0 612 792", extra_objects: list[tuple[int, bytes]] | None = None,
                 version: str = "1.7") -> bytes:
    """One page painting shading 5 0 R (8.7.4.2 sh) inside a rectangular clip: q <clip> re W n /Sh0 sh Q."""
    content = b"q %s re W n /Sh0 sh Q\n" % clip
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Shading << /Sh0 5 0 R >> >>")),
        (4, stream(b"", content)),
        (5, shading),
    ] + (extra_objects or []), version=version, binary=True)


def gen_shading_type1() -> bytes:
    """8.7.4.5.2 Table 78 function-based shading: DeviceRGB, Domain [0 1 0 1] mapped by Matrix [200 0 0 200 100 400] onto
    the square 100..300 x 400..600; Function a 7.10.2 Type 0 sampled function with 2 inputs and 3 outputs, 2 x 2 samples at
    8 bits: (0,0) red, (1,0) green, (0,1) blue, (1,1) white, interpolated bilinearly."""
    samples = bytes([255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255])
    return shading_page(
        b"<< /ShadingType 1 /ColorSpace /DeviceRGB /Domain [0 1 0 1] /Matrix [200 0 0 200 100 400] /Function 6 0 R >>",
        extra_objects=[(6, stream(b"/FunctionType 0 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] /Size [2 2] /BitsPerSample 8",
                                  samples))])


def gen_shading_type2() -> bytes:
    """8.7.4.5.3 Table 79 axial shading: Coords [72 400 540 400], Domain default [0 1], a 7.10.3 Type 2 function from red to
    blue, Extend [true false]: left of x = 72 is red, right of x = 540 unpainted; clipped to 0 300 612 200."""
    return shading_page(
        b"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [72 400 540 400] "
        b"/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> /Extend [true false] >>",
        clip=b"0 300 612 200")


def gen_shading_type3() -> bytes:
    """8.7.4.5.4 Table 80 radial shading with non-nested circles (a cone): Coords [200 400 20 400 420 100], red to blue,
    Extend [true true]. Where blend circles overlap, the greatest s decides the colour."""
    return shading_page(
        b"<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [200 400 20 400 420 100] "
        b"/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> /Extend [true true] >>",
        clip=b"0 200 612 400")


def gen_shading_type4() -> bytes:
    """8.7.4.5.5 Table 81 free-form triangle mesh: BitsPerFlag 2, BitsPerCoordinate 12, BitsPerComponent 4, DeviceRGB, so a
    vertex is 2 + 12 + 12 + 3 x 4 = 38 bits padded to 40. Flags 0 0 0 1 2 make three triangles: (v0 v1 v2), (v1 v2 v3) and
    (v1 v3 v4). Decode [0 4095 0 4095 0 1 0 1 0 1] so raw coordinates are user-space units."""
    vertices = [(0, 100, 100, (15, 0, 0)), (0, 300, 100, (0, 15, 0)), (0, 200, 300, (0, 0, 15)),
                (1, 400, 300, (15, 0, 0)), (2, 300, 500, (0, 15, 0))]
    w = BitWriter()
    for flag, x, y, rgb in vertices:
        w.write(flag, 2)
        w.write(x, 12)
        w.write(y, 12)
        for c in rgb:
            w.write(c, 4)
        w.align()
    return shading_page(stream(
        b"/ShadingType 4 /ColorSpace /DeviceRGB /BitsPerCoordinate 12 /BitsPerComponent 4 /BitsPerFlag 2 "
        b"/Decode [0 4095 0 4095 0 1 0 1 0 1]", w.data()))


def gen_shading_type5() -> bytes:
    """8.7.4.5.6 Table 82 lattice-form triangle mesh: VerticesPerRow 3, three rows, BitsPerCoordinate 12, BitsPerComponent 4
    with a Type 2 Function of t (red to blue), so a vertex is 12 + 12 + 4 = 28 bits padded to 32 (pdf.js does not pad).
    Rows at y 100, 250, 400, columns at x 100, 250, 400; t = (column + row) / 4 encoded in 4 bits."""
    w = BitWriter()
    for row in range(3):
        for column in range(3):
            w.write(100 + 150 * column, 12)
            w.write(100 + 150 * row, 12)
            w.write(mesh_raw((column + row) / 4, 0, 1, 4), 4)
            w.align()
    return shading_page(stream(
        b"/ShadingType 5 /ColorSpace /DeviceRGB /BitsPerCoordinate 12 /BitsPerComponent 4 /VerticesPerRow 3 "
        b"/Decode [0 4095 0 4095 0 1] /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>", w.data()))


# Four patches sharing edges through flags 0, 1, 2 and 3 (8.7.4.5.7 Table 84): corners (p00, p03, p33, p30), straight edges.
PATCH_CORNERS = [((100, 100), (100, 250), (250, 250), (250, 100)),
                 ((100, 250), (250, 250), (250, 400), (100, 400)),
                 ((250, 400), (100, 400), (100, 550), (250, 550)),
                 ((250, 550), (250, 400), (400, 400), (400, 550))]
# Stream order of the control points by (column i, row j): 12 for Coons (8.7.4.5.7), 16 for tensor (8.7.4.5.8, Table 85).
RING = [(0, 0), (0, 1), (0, 2), (0, 3), (1, 3), (2, 3), (3, 3), (3, 2), (3, 1), (3, 0), (2, 0), (1, 0)]
INNER = [(1, 1), (1, 2), (2, 2), (2, 1)]


def patch_point(corners, i: int, j: int) -> tuple[float, float]:
    """p_ij of a straight-edged patch: the bilinear blend of its corners at u = i/3, v = j/3."""
    (p00, p03, p33, p30) = corners
    u, v = i / 3, j / 3
    x = (1 - u) * ((1 - v) * p00[0] + v * p03[0]) + u * ((1 - v) * p30[0] + v * p33[0])
    y = (1 - u) * ((1 - v) * p00[1] + v * p03[1]) + u * ((1 - v) * p30[1] + v * p33[1])
    return x, y


def patch_mesh(tensor: bool, bits_coordinate: int, bits_component: int, colours) -> bytes:
    """Patch mesh data for PATCH_CORNERS with flags 0 1 2 3: a flag-0 patch writes every point and four colours, the others
    skip the four points and two colours shared with the previous patch (Tables 84 and 85). The widths used make every patch a
    whole number of bytes, so the per-patch padding question (Broadside pads, pdf.js and PDFBox do not) does not arise."""
    order = RING + (INNER if tensor else [])
    w = BitWriter()
    for flag, corners in enumerate(PATCH_CORNERS):
        w.write(flag, 8)
        points = order if flag == 0 else order[4:]
        for (i, j) in points:
            x, y = patch_point(corners, i, j)
            w.write(mesh_raw(x, 0, 1000, bits_coordinate), bits_coordinate)
            w.write(mesh_raw(y, 0, 1000, bits_coordinate), bits_coordinate)
        for colour in (colours[flag] if flag == 0 else colours[flag][2:]):
            for c in colour:
                w.write(c, bits_component)
    return w.data()


def gen_shading_type6() -> bytes:
    """8.7.4.5.7 Tables 83-84 Coons patch mesh: four patches with flags 0, 1, 2, 3; BitsPerCoordinate 32 (Decode 0..1000),
    BitsPerComponent 16, BitsPerFlag 8, DeviceRGB. Corner colours (c1..c4 at p00 p03 p33 p30) per patch; implicit ones repeat."""
    r, g, b, k = (65535, 0, 0), (0, 65535, 0), (0, 0, 65535), (0, 0, 0)
    colours = [[r, g, b, k], [g, b, r, g], [r, g, b, r], [b, r, g, b]]
    return shading_page(stream(
        b"/ShadingType 6 /ColorSpace /DeviceRGB /BitsPerCoordinate 32 /BitsPerComponent 16 /BitsPerFlag 8 "
        b"/Decode [0 1000 0 1000 0 1 0 1 0 1]", patch_mesh(False, 32, 16, colours)))


def gen_shading_type7() -> bytes:
    """8.7.4.5.8 Table 85 tensor-product patch mesh: four patches with flags 0, 1, 2, 3; BitsPerCoordinate 24 (Decode
    0..1000), BitsPerComponent 8, BitsPerFlag 8, DeviceCMYK; the 16 points in stream order 1 p00 ... 16 p21."""
    c, m, y, k = (255, 0, 0, 0), (0, 255, 0, 0), (0, 0, 255, 0), (0, 0, 0, 255)
    colours = [[c, m, y, k], [m, y, c, m], [c, m, y, c], [y, c, m, y]]
    return shading_page(stream(
        b"/ShadingType 7 /ColorSpace /DeviceCMYK /BitsPerCoordinate 24 /BitsPerComponent 8 /BitsPerFlag 8 "
        b"/Decode [0 1000 0 1000 0 1 0 1 0 1 0 1]", patch_mesh(True, 24, 8, colours)))


def pattern_page(content: bytes, resources: bytes, objects: list[tuple[int, bytes]]) -> bytes:
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources " + resources)),
        (4, stream(b"", content)),
    ] + objects, binary=True)


def gen_pattern_tiling_colored() -> bytes:
    """8.7.3.1 Table 74 and 8.7.3.2 coloured tiling pattern: PaintType 1, TilingType 1, BBox [0 0 20 20], XStep 25, YStep 25,
    Matrix [1 0 0 1 10 10]; the cell paints a red and a blue square with rg. The page scales by 2 (cm) before the fill: the
    pattern is not scaled, because the pattern matrix maps to the page's default space (8.7.2)."""
    return pattern_page(
        b"2 0 0 2 0 0 cm /Pattern cs /P1 scn 0 0 200 200 re f\n",
        b"<< /Pattern << /P1 5 0 R >> >>",
        [(5, stream(b"/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 20 20] /XStep 25 /YStep 25 "
                    b"/Matrix [1 0 0 1 10 10] /Resources << >>",
                    b"1 0 0 rg 0 0 10 10 re f 0 0 1 rg 10 10 10 10 re f"))])


def gen_pattern_tiling_uncolored() -> bytes:
    """8.7.3.3 uncoloured tiling pattern: PaintType 2, colour space /Cs1 [/Pattern /DeviceRGB], 0.8 0.2 0 /P1 scn; the cell
    has no colour operators (a stencil painted in the underlying colour)."""
    return pattern_page(
        b"/Cs1 cs 0.8 0.2 0 /P1 scn 50 50 300 300 re f\n",
        b"<< /ColorSpace << /Cs1 [/Pattern /DeviceRGB] >> /Pattern << /P1 5 0 R >> >>",
        [(5, stream(b"/Type /Pattern /PatternType 1 /PaintType 2 /TilingType 2 /BBox [0 0 12 12] /XStep 15 /YStep 15 "
                    b"/Resources << >>", b"0 0 m 12 0 l 6 12 l f"))])


def gen_pattern_shading() -> bytes:
    """8.7.4.1 Table 75 shading pattern: PatternType 2, Matrix [0.5 0 0 0.5 0 0], an axial shading with a Background (light
    gray, 8.7.4.3 Table 77) and an ExtGState with CA 0.5; the page fills a rectangle with it (re f)."""
    return pattern_page(
        b"/Pattern cs /P1 scn 50 50 500 500 re f\n",
        b"<< /Pattern << /P1 5 0 R >> >>",
        [(5, b"<< /Type /Pattern /PatternType 2 /Matrix [0.5 0 0 0.5 0 0] /Shading 6 0 R /ExtGState << /CA 0.5 >> >>"),
         (6, b"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [200 0 800 0] /Background [0.9 0.9 0.9] "
             b"/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >>")])


def gen_pattern_in_form() -> bytes:
    """8.7.2 pattern in a form XObject: the form (Matrix [0.5 0 0 0.5 100 100]) has its own Pattern resource and fills with
    it; the page paints the form after 1 0 0 1 50 50 cm, so the pattern matrix maps to the form's space at Do."""
    return pattern_page(
        b"1 0 0 1 50 50 cm /Fm0 Do\n",
        b"<< /XObject << /Fm0 5 0 R >> >>",
        [(5, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 400 400] /Matrix [0.5 0 0 0.5 100 100] "
                    b"/Resources << /Pattern << /P1 6 0 R >> >>", b"/Pattern cs /P1 scn 0 0 400 400 re f")),
         (6, stream(b"/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 20 20] /XStep 20 /YStep 20 "
                    b"/Resources << >>", b"0 0.5 0 rg 0 0 10 10 re f"))])


def gen_shading_radial_cases() -> bytes:
    """8.7.4.5.4 Table 80 and Figures 34-36: radial shadings (red to blue, DeviceRGB) in six 180 x 180 cells, each painted
    with sh inside a re W n clip, except the last, a shading pattern (8.7.4.1). Top row, left to right: A a sphere, the
    starting circle a point inside the ending circle (Figure 35 left), with a Background (Table 77) that sh ignores; B a
    sphere, the ending circle a point inside the starting circle (Figure 35 right); C an inner circle of radius 15 inside
    the ending circle, extended at the larger end (Figure 36), so the whole cell is painted. Bottom row: D the starting
    circle inside the ending circle and touching it at one point (|centre distance| = r1 - r0, so the quadratic in s is
    linear); E circles touching from outside (|centre distance| = r0 + r1), extended at both ends (a cone, Figure 34);
    F shading A as a shading pattern translated into the cell, its Background filling the cell outside the circles."""
    cells = [(21, 591), (216, 591), (411, 591), (21, 396), (216, 396), (411, 396)]
    function = b"/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >>"

    def radial(coords: str, extra: str = "") -> bytes:
        return b"<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [%s] %s %s >>" % (
            coords.encode(), function, extra.encode())

    (ax, ay), (bx, by), (cx, cy), (dx, dy), (ex, ey), (fx, fy) = [(x + 90, y + 90) for x, y in cells]
    shadings = [
        radial(f"{ax - 25} {ay + 25} 0 {ax} {ay} 70", "/Background [0.8 0.8 0.8]"),
        radial(f"{bx} {by} 70 {bx + 25} {by + 25} 0"),
        radial(f"{cx} {cy} 15 {cx + 15} {cy} 50", "/Extend [false true]"),
        radial(f"{dx - 30} {dy} 30 {dx} {dy} 60"),
        radial(f"{ex - 45} {ey} 15 {ex + 15} {ey} 45", "/Extend [true true]"),
    ]
    content = b"".join(b"q %d %d 180 180 re W n /Sh%d sh Q\n" % (x, y, i) for i, (x, y) in enumerate(cells[:5]))
    content += b"/Pattern cs /P0 scn %d %d 180 180 re f\n" % cells[5]
    names = b" ".join(b"/Sh%d %d 0 R" % (i, 5 + i) for i in range(5))
    resources = b" /Resources << /Shading << %s >> /Pattern << /P0 10 0 R >> >>" % names
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=resources)),
        (4, stream(b"", content)),
        *[(5 + i, shading) for i, shading in enumerate(shadings)],
        (10, b"<< /Type /Pattern /PatternType 2 /Matrix [1 0 0 1 %d %d] /Shading 5 0 R >>" % (fx - ax, fy - ay)),
    ], version="1.7", binary=True)


def gen_pattern_recursive() -> bytes:
    """Broken (8.7.3.1): the tiling pattern's cell fills with the pattern itself, an endless recursion."""
    return pattern_page(
        b"/Pattern cs /P1 scn 0 0 200 200 re f\n",
        b"<< /Pattern << /P1 5 0 R >> >>",
        [(5, stream(b"/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 20 20] /XStep 20 /YStep 20 "
                    b"/Resources << /Pattern << /P1 5 0 R >> >>", b"/Pattern cs /P1 scn 0 0 10 10 re f"))])


def gen_shading_mesh_truncated() -> bytes:
    """Broken (8.7.4.5.5): a Type 4 mesh with two whole triangles (flags 0 0 0 1) whose data stops in the middle of a fifth
    vertex (flag 2): 5 bytes per vertex, 22 bytes in all."""
    vertices = [(0, 100, 100, (15, 0, 0)), (0, 300, 100, (0, 15, 0)), (0, 200, 300, (0, 0, 15)),
                (1, 400, 300, (15, 0, 0)), (2, 300, 500, (0, 15, 0))]
    w = BitWriter()
    for flag, x, y, rgb in vertices:
        w.write(flag, 2)
        w.write(x, 12)
        w.write(y, 12)
        for c in rgb:
            w.write(c, 4)
        w.align()
    return shading_page(stream(
        b"/ShadingType 4 /ColorSpace /DeviceRGB /BitsPerCoordinate 12 /BitsPerComponent 4 /BitsPerFlag 2 "
        b"/Decode [0 4095 0 4095 0 1 0 1 0 1]", w.data()[:22]))




# Content streams: text, form XObjects, graphics state parameters, marked content (issue #56)

def gen_form_xobject_nested() -> bytes:
    """8.10.1 form XObjects: the page paints form A (/Matrix [2 0 0 2 100 100], /BBox [0 0 50 50], its own
    /Resources with form B and font F1, /StructParents 3); A paints form B, which has no /Resources and so
    uses A's (7.8.3: F1 resolves through them); then the page paints form C, whose own resources name C
    itself: a cycle (one ContentFormCycle diagnostic, C's content runs once)."""
    content = b"q /FA Do Q /FC Do\n"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /FA 5 0 R /FC 7 0 R >> >>")),
        (4, stream(b"", content)),
        (5, stream(b"/Type /XObject /Subtype /Form /Matrix [2 0 0 2 100 100] /BBox [0 0 50 50] /StructParents 3"
                   b" /Resources << /XObject << /FB 6 0 R >> /Font << /F1 8 0 R >> >>",
                   b"0 0 10 10 re f /FB Do")),
        (6, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 20 20]",
                   b"BT /F1 12 Tf 1 2 Td (B) Tj ET 5 5 m 6 6 l S")),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 30 30] /Resources << /XObject << /FC 7 0 R >> >>",
                   b"1 1 m 2 2 l S /FC Do")),
        (8, HELVETICA),
    ])


def gen_extgstate_params() -> bytes:
    """8.4.5 Table 57 graphics state parameter dictionaries (PDF 2.0): GS1 sets LW LC LJ ML D RI OP op OPM Font FL SA
    BM CA ca AIS TK UseBlackPtComp and a Luminosity soft mask (11.6.5.1 Table 142) whose group G (11.6.6) is a
    DeviceGray transparency group, with BC and TR /Identity; GS2 sets SM, HTO, BG2/UCR2 (Type 2 functions, 7.10.3),
    TR2 /Identity, HT /Default, a deprecated blend-mode array whose first known name is Screen, and SMask /None.
    The first rectangle is painted under GS1 with the CTM scaled by 2 (the soft mask records that CTM), the second
    after Q under GS1 then GS2."""
    content = b"q 2 0 0 2 0 0 cm /GS1 gs 0 0 10 10 re f Q /GS1 gs /GS2 gs 20 20 10 10 re S\n"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /ExtGState << /GS1 5 0 R /GS2 6 0 R >> >>")),
        (4, stream(b"", content)),
        (5, b"<< /Type /ExtGState /LW 3 /LC 1 /LJ 2 /ML 5 /D [[4 2] 1] /RI /Saturation /OP true /op false /OPM 1"
            b" /Font [9 0 R 14] /FL 2 /SA true /BM /Multiply /CA 0.5 /ca 0.25 /AIS true /TK false /UseBlackPtComp /ON"
            b" /SMask << /Type /Mask /S /Luminosity /G 7 0 R /BC [0.5] /TR /Identity >> >>"),
        (6, b"<< /Type /ExtGState /SM 0.5 /HTO [1 2] /BG2 8 0 R /UCR2 8 0 R /TR2 /Identity /HT /Default"
            b" /BM [/BroadsideUnknown /Screen] /SMask /None >>"),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Group << /S /Transparency /CS /DeviceGray >>",
                   b"0.5 g 0 0 10 10 re f")),
        (8, b"<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >>"),
        (9, HELVETICA),
    ], version="2.0", trailer_extra=b" /ID [<%s> <%s>]" % (file_id("extgstate-params").hex().encode(), file_id("extgstate-params").hex().encode()))


def gen_transfer_functions() -> bytes:
    """10.5 transfer functions set through 8.4.5 Table 57 (TR, TR2), on a Letter page in rows of 100 x 100 patches from x = 40
    every 140 (ISO 32000-2 deprecates TR in PDF 2.0; the file is PDF 1.7). Functions (7.10): Square f(x) = x^2, Invert
    1 - x, Root x^0.5 (Type 2), PsInvert {1 exch sub} (Type 4) and Sampled (Type 0, 5 samples 0 200 60 230 255 / 255,
    linear between them).
    Row 1 (y 640), TR Square (one function for every component): 0.25 g, 0.75 g, 0.2 0.5 0.8 rg, and image Im0 (2 x 1
    DeviceGray, samples 64 and 192).
    Row 2 (y 500), TR [Invert Square Root Invert] (red, green, blue, gray: an RGB device uses the first three): 0.25 g,
    0.2 0.5 0.8 rg, 1 1 1 rg, Im0.
    Row 3 (y 360), TR2 PsInvert: 0.25 g, 0.2 0.5 0.8 rg; then in q/Q TR2 /Default 0.25 g; then in q/Q TR /Identity 0.75 g.
    Row 4 (y 220), TR2 [Sampled Square Root Invert] with TR Invert in the same dictionary (TR2 wins): 0.6 0.6 0.6 rg,
    Separation /All at tint 0.5 (1 - tint on every component, then the functions), Separation /None at 0.5 (paints nothing,
    the page shows), and a DeviceGray axial shading 0 to 1 across the patch (sh in a clip).
    Row 5 (y 130): under TR Square, a 10-wide 0.5 g stroke from x 40 to 560."""
    square = b"<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 2 >>"
    invert = b"<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>"
    root = b"<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 0.5 >>"
    content = (b"q /Square gs 0.25 g 40 640 100 100 re f 0.75 g 180 640 100 100 re f 0.2 0.5 0.8 rg 320 640 100 100 re f"
               b" q 100 0 0 100 460 640 cm /Im0 Do Q Q\n"
               b"q /Four gs 0.25 g 40 500 100 100 re f 0.2 0.5 0.8 rg 180 500 100 100 re f 1 1 1 rg 320 500 100 100 re f"
               b" q 100 0 0 100 460 500 cm /Im0 Do Q Q\n"
               b"q /PsInvert gs 0.25 g 40 360 100 100 re f 0.2 0.5 0.8 rg 180 360 100 100 re f"
               b" q /Default gs 0.25 g 320 360 100 100 re f Q q /Identity gs 0.75 g 460 360 100 100 re f Q Q\n"
               b"q /Sampled gs 0.6 0.6 0.6 rg 40 220 100 100 re f /CS0 cs 0.5 scn 180 220 100 100 re f"
               b" /CS1 cs 0.5 scn 320 220 100 100 re f q 460 220 100 100 re W n /Sh0 sh Q Q\n"
               b"q /Square gs 10 w 0.5 G 40 130 m 560 130 l S Q\n")
    resources = (b" /Resources << /ExtGState << /Square << /TR " + square + b" >> /Four << /TR [" + invert + b" " + square
                 + b" " + root + b" " + invert + b"] >> /PsInvert << /TR2 6 0 R >> /Default << /TR2 /Default >>"
                 b" /Identity << /TR /Identity >> /Sampled << /TR " + invert + b" /TR2 [7 0 R " + square + b" " + root + b" "
                 + invert + b"] >> >> /XObject << /Im0 5 0 R >> /ColorSpace << /CS0 [/Separation /All /DeviceGray " + invert
                 + b"] /CS1 [/Separation /None /DeviceGray " + invert + b"] >> /Shading << /Sh0 << /ShadingType 2"
                 b" /ColorSpace /DeviceGray /Coords [460 0 560 0] /Function << /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1]"
                 b" /N 1 >> /Extend [true true] >> >> >>")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=resources)),
        (4, stream(b"", content)),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8",
                   bytes([64, 192]))),
        (6, stream(b"/FunctionType 4 /Domain [0 1] /Range [0 1]", b"{1 exch sub}")),
        (7, stream(b"/FunctionType 0 /Domain [0 1] /Range [0 1] /Size [5] /BitsPerSample 8", bytes([0, 200, 60, 230, 255]))),
    ])


def gen_overprint() -> bytes:
    """8.6.7 overprint control (OP, op, OPM; Table 57) and 11.7.4.5 Table 146, for overprint preview: 20 cells on a Letter page,
    4 per row from x = 36 every 144, rows from the top every 150 (row r's cell origin is y = 612 - 150 r). In each cell a
    backdrop square (x0, y0 + 40, 80 x 80) is painted first, then an overlay square (x0 + 40, y0, 80 x 80) under an ExtGState:
    /Knock (OP false), /Op0 (OP true, OPM 0), /Op1 (OP true, OPM 1), /Stroke (OP true, op false, OPM 1). The middle
    40 x 40 is where they overlap. Spot colours: /Orange = Separation /BroadsideOrange (alternate DeviceCMYK 0 0.6 1 0),
    /Green = Separation /BroadsideGreen (0.8 0 1 0), /Cyan = Separation /Cyan (a process colourant), /MG = DeviceN
    [/Magenta /BroadsideGreen] (Type 4 tint transform to 0.8g m g 0).
    Row 0: cyan backdrop, magenta overlay under Knock, Op0, Op1; 0.6 0 0.3 0 k under 0 0.5 0 0.2 k with Op1.
    Row 1: Op1 with every component 0 (0 0 0 0 k over 0.2 0.8 0.4 0 k: paints nothing); Op1 0.5 g and 1 g over cyan
    (DeviceGray, a process space, replaces every process colourant: 1 g knocks out to white where 0 0 0 0 k did not);
    Stroke: a magenta overlay fill knocks out, then a yellow 10-wide vertical stroke at x0 + 60 from y0 to y0 + 120
    overprints.
    Row 2: Orange over cyan (Knock, Op0); magenta (Op0) over Orange; 0.5 g (Op1) over Orange 0.8.
    Row 3: Separation /Cyan over magenta (Op0); MG 0.5 1 over cyan (Op0); Orange over Green (Op0); MG 1 0 over Green (Knock).
    Row 4: a 2 x 2 DeviceCMYK image over Orange (Op0, Knock); a DeviceCMYK axial shading cyan to magenta over Orange (Op1, sh
    in a clip); an 8 x 8 checkerboard stencil mask in 0 1 0 0 k over cyan (Op1)."""
    def cell(index: int, backdrop: bytes, overlay: bytes) -> bytes:
        x = 36 + (index % 4) * 144
        y = 612 - (index // 4) * 150
        return (b"q %s %d %d 80 80 re f Q\n" % (backdrop, x, y + 40)
                + b"q " + overlay.replace(b"$X", b"%d" % (x + 40)).replace(b"$Y", b"%d" % y).replace(b"$S", b"%d" % (x + 60))
                .replace(b"$T", b"%d" % (y + 120)) + b" Q\n")

    square = b"$X $Y 80 80 re f"
    image = b"q 80 0 0 80 $X $Y cm /Im0 Do Q"
    content = b"".join([
        cell(0, b"1 0 0 0 k", b"/Knock gs 0 1 0 0 k " + square),
        cell(1, b"1 0 0 0 k", b"/Op0 gs 0 1 0 0 k " + square),
        cell(2, b"1 0 0 0 k", b"/Op1 gs 0 1 0 0 k " + square),
        cell(3, b"0.6 0 0.3 0 k", b"/Op1 gs 0 0.5 0 0.2 k " + square),
        cell(4, b"0.2 0.8 0.4 0 k", b"/Op1 gs 0 0 0 0 k " + square),
        cell(5, b"1 0 0 0 k", b"/Op1 gs 0.5 g " + square),
        cell(6, b"1 0 0 0 k", b"/Op1 gs 1 g " + square),
        cell(7, b"1 0 0 0 k", b"/Stroke gs 0 1 0 0 k " + square + b" 0 0 1 0 K 10 w $S $Y m $S $T l S"),
        cell(8, b"1 0 0 0 k", b"/Knock gs /Orange cs 1 scn " + square),
        cell(9, b"1 0 0 0 k", b"/Op0 gs /Orange cs 1 scn " + square),
        cell(10, b"/Orange cs 1 scn", b"/Op0 gs 0 1 0 0 k " + square),
        cell(11, b"/Orange cs 0.8 scn", b"/Op1 gs 0.5 g " + square),
        cell(12, b"0 1 0 0 k", b"/Op0 gs /Cyan cs 1 scn " + square),
        cell(13, b"1 0 0 0 k", b"/Op0 gs /MG cs 0.5 1 scn " + square),
        cell(14, b"/Green cs 1 scn", b"/Op0 gs /Orange cs 1 scn " + square),
        cell(15, b"/Green cs 1 scn", b"/Knock gs /MG cs 1 0 scn " + square),
        cell(16, b"/Orange cs 1 scn", b"/Op0 gs " + image),
        cell(17, b"/Orange cs 1 scn", b"/Knock gs " + image),
        cell(18, b"/Orange cs 1 scn", b"/Op1 gs $X $Y 80 80 re W n q 80 0 0 80 $X $Y cm /Sh0 sh Q"),
        cell(19, b"1 0 0 0 k", b"/Op1 gs 0 1 0 0 k q 80 0 0 80 $X $Y cm /Im1 Do Q"),
    ])
    orange = b"<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 0.6 1 0] /N 1 >>"
    green = b"<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0.8 0 1 0] /N 1 >>"
    cyan = b"<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [1 0 0 0] /N 1 >>"
    resources = (b" /Resources << /ExtGState << /Knock << /OP false /op false /OPM 0 >> /Op0 << /OP true /op true /OPM 0 >>"
                 b" /Op1 << /OP true /op true /OPM 1 >> /Stroke << /OP true /op false /OPM 1 >> >>"
                 b" /ColorSpace << /Orange [/Separation /BroadsideOrange /DeviceCMYK " + orange + b"]"
                 b" /Green [/Separation /BroadsideGreen /DeviceCMYK " + green + b"]"
                 b" /Cyan [/Separation /Cyan /DeviceCMYK " + cyan + b"]"
                 b" /MG [/DeviceN [/Magenta /BroadsideGreen] /DeviceCMYK 7 0 R] >>"
                 b" /XObject << /Im0 5 0 R /Im1 6 0 R >>"
                 b" /Shading << /Sh0 << /ShadingType 2 /ColorSpace /DeviceCMYK /Coords [0 0 1 0] /Function << /FunctionType 2"
                 b" /Domain [0 1] /C0 [1 0 0 0] /C1 [0 1 0 0] /N 1 >> /Extend [true true] >> >> >>")
    checkerboard = bytes([0xAA if row % 2 == 0 else 0x55 for row in range(8)])
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=resources)),
        (4, stream(b"", content)),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceCMYK /BitsPerComponent 8",
                   bytes([255, 0, 0, 0, 0, 255, 0, 0, 0, 0, 255, 0, 0, 0, 0, 255]))),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 8 /Height 8 /ImageMask true /Decode [1 0]", checkerboard)),
        (7, stream(b"/FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1 0 1]", b"{dup 0.8 mul 3 1 roll 0}")),
    ])


BLEND_MODES = ["Normal", "Multiply", "Screen", "Overlay", "Darken", "Lighten", "ColorDodge", "ColorBurn", "HardLight",
               "SoftLight", "Difference", "Exclusion", "Hue", "Saturation", "Color", "Luminosity"]


def gen_transparency_blend_modes() -> bytes:
    """11.3.5 Tables 134 and 135, 11.6.3, 11.6.4.4: the 16 standard blend modes, each at nonstroking alpha 1 and 0.5, over
    a gradient backdrop. The page is a 4 x 4 grid of 153 x 198 cells, the modes in table order left to right, top to
    bottom. In each cell an axial shading (8.7.4.5.3) from yellow (1 0.9 0.1) at x = 8 to dark blue (0.1 0.2 0.6) at
    x = 145, painted with sh inside a 137 x 178 clip from (8, 10), is the backdrop; a rectangle in (0.2 0.7 0.9), from
    x = 20 to 133, is filled over it at y 110..170 under /BM mode /ca 1 and at y 30..90 under /BM mode /ca 0.5. The
    band y 90..110 shows the backdrop alone."""
    cells = []
    for index, mode in enumerate(BLEND_MODES):
        x = (index % 4) * 153
        y = 792 - (index // 4 + 1) * 198
        cells.append(b"q 1 0 0 1 %d %d cm q 8 10 137 178 re W n /Sh0 sh Q 0.2 0.7 0.9 rg "
                     b"q /G%dA gs 20 110 113 60 re f Q q /G%dH gs 20 30 113 60 re f Q Q\n" % (x, y, index, index))
    states = b" ".join(b"/G%dA << /BM /%s /ca 1 >> /G%dH << /BM /%s /ca 0.5 >>" % (i, m.encode(), i, m.encode())
                       for i, m in enumerate(BLEND_MODES))
    shading = (b"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [8 0 145 0] /Function << /FunctionType 2 /Domain [0 1]"
               b" /C0 [1 0.9 0.1] /C1 [0.1 0.2 0.6] /N 1 >> >>")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << /ExtGState << " + states + b" >> /Shading << /Sh0 5 0 R >> >>")),
        (4, stream(b"", b"".join(cells))),
        (5, shading),
    ], version="1.7")


def disc(cx: float, cy: float, r: float) -> bytes:
    """A circle of radius ``r`` about (cx, cy) as four cubic Bezier arcs (8.5.2.2), closed."""
    k = 0.5523 * r
    return (b"%g %g m %g %g %g %g %g %g c %g %g %g %g %g %g c %g %g %g %g %g %g c %g %g %g %g %g %g c h"
            % (cx + r, cy,
               cx + r, cy + k, cx + k, cy + r, cx, cy + r,
               cx - k, cy + r, cx - r, cy + k, cx - r, cy,
               cx - r, cy - k, cx - k, cy - r, cx, cy - r,
               cx + k, cy - r, cx + r, cy - k, cx + r, cy))


def gen_transparency_groups() -> bytes:
    """11.4.5, 11.4.6, 11.4.7, 11.6.6 Table 145, 11.7.4.4: transparency groups. Page 1 (no page group) is a 2 x 4 grid of
    306 x 198 cells, each over a DeviceRGB axial shading from yellow (1 0.9 0.1) to dark blue (0.1 0.2 0.6) across the
    cell (8.7.4.5.3). In rows 1 and 2 a group XObject holds four overlapping discs of radius 40 (red, green, blue and
    yellow, after Figure 74) painted with /BM /Multiply inside it: row 1 isolated (/I true), row 2 non-isolated; the left
    column knockout (/K true), the right not. Row 3 left: the same discs in an isolated group painted with /ca 0.5 and
    /BM /Multiply at Do; right: cyan, magenta and yellow discs (DeviceCMYK, Multiply) in an isolated group with
    /CS /DeviceCMYK, beside the same discs in an isolated /CS /DeviceRGB group. Row 4 left: a rectangle filled red and
    stroked 16 wide in blue with b under /CA 0.5 (one object, 11.7.4.4: the stroke does not show the fill through it);
    right: a non-isolated group at /ca 0.5 holding two overlapping black squares. Page 2 has a page group
    /CS /DeviceCMYK: cyan and magenta discs at /ca 0.5 overlap, a yellow disc multiplies over them, on white."""
    shading = (b"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 306 0] /Function << /FunctionType 2 /Domain [0 1]"
               b" /C0 [1 0.9 0.1] /C1 [0.1 0.2 0.6] /N 1 >> >>")
    rgb_discs = (b"1 0 0 rg " + disc(-25, 25, 40) + b" f 0 1 0 rg " + disc(25, 25, 40) + b" f "
                 b"0 0 1 rg " + disc(-25, -25, 40) + b" f 1 1 0 rg " + disc(25, -25, 40) + b" f")
    cmy_discs = (b"1 0 0 0 k " + disc(0, 25, 35) + b" f 0 1 0 0 k " + disc(-22, -12, 35) + b" f "
                 b"0 0 1 0 k " + disc(22, -12, 35) + b" f")
    states = (b"/ExtGState << /M << /BM /Multiply >> /HM << /BM /Multiply /ca 0.5 >> /H << /ca 0.5 >> "
              b"/HS << /CA 0.5 >> >>")
    resources = b"/Resources << " + states + b" >>"

    def form(group: bytes, content: bytes, bbox: bytes = b"[-80 -80 80 80]") -> bytes:
        return stream(b"/Type /XObject /Subtype /Form /BBox " + bbox + b" /Group << /S /Transparency " + group + b" >> "
                      + resources, content)

    forms = [
        form(b"/I true /K true", b"/M gs " + rgb_discs),          # 6: isolated knockout
        form(b"/I true", b"/M gs " + rgb_discs),                  # 7: isolated
        form(b"/K true", b"/M gs " + rgb_discs),                  # 8: non-isolated knockout
        form(b"", b"/M gs " + rgb_discs),                         # 9: non-isolated
        form(b"/I true /CS /DeviceCMYK", b"/M gs " + cmy_discs),  # 10: CMYK
        form(b"/I true /CS /DeviceRGB", b"/M gs " + cmy_discs),   # 11: RGB
        form(b"", b"0 g -60 -40 80 80 re f -20 -40 80 80 re f"),  # 12: two black squares
    ]
    cells = []

    def cell(column: int, row: int, body: bytes) -> None:
        x = column * 306
        y = 792 - (row + 1) * 198
        cells.append(b"q 1 0 0 1 %d %d cm q 0 0 306 198 re W n /Sh0 sh Q %s Q\n" % (x, y, body))

    cell(0, 0, b"q 1 0 0 1 153 99 cm /G6 Do Q")
    cell(1, 0, b"q 1 0 0 1 153 99 cm /G7 Do Q")
    cell(0, 1, b"q 1 0 0 1 153 99 cm /G8 Do Q")
    cell(1, 1, b"q 1 0 0 1 153 99 cm /G9 Do Q")
    cell(0, 2, b"q /HM gs 1 0 0 1 153 99 cm /G7 Do Q")
    cell(1, 2, b"q 1 0 0 1 80 99 cm /G10 Do Q q 1 0 0 1 226 99 cm /G11 Do Q")
    cell(0, 3, b"q /HS gs 16 w 1 0 0 rg 0 0 1 RG 83 49 140 100 re b Q")
    cell(1, 3, b"q /H gs 1 0 0 1 153 99 cm /G12 Do Q")
    xobjects = b" ".join(b"/G%d %d 0 R" % (n, n) for n in range(6, 13))
    page2 = (b"/H gs 1 0 0 0 k " + disc(256, 420, 90) + b" f 0 1 0 0 k " + disc(356, 420, 90) + b" f "
             b"/M gs 0 0 1 0 k " + disc(306, 340, 90) + b" f")
    return simple_file([
        (1, catalog()),
        (2, pages([3, 13])),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << " + states + b" /Shading << /Sh0 5 0 R >> /XObject << " + xobjects + b" >> >>")),
        (4, stream(b"", b"".join(cells))),
        (5, shading),
        *[(6 + i, f) for i, f in enumerate(forms)],
        (13, page(contents=14, resources=False,
                  extra=b" /Group << /S /Transparency /CS /DeviceCMYK >> /Resources << " + states + b" >>")),
        (14, stream(b"", page2)),
    ], version="1.7")


def gen_transparency_soft_masks() -> bytes:
    """11.5, 11.6.4.3, 11.6.5.1 Table 142 (SMask, TR, BC), 11.6.6: soft masks in the graphics state. A 2 x 3 grid of 306 x 264
    cells, each over a DeviceRGB axial shading from yellow (1 0.9 0.1) to dark blue (0.1 0.2 0.6), each painting a red
    240 x 200 rectangle (or a group) about the cell centre under a soft mask. The luminosity masks' group (/CS /DeviceGray,
    BBox [-100 -80 100 80] about the centre) is a horizontal gray axial shading from black to white; the alpha masks' group
    is an opaque disc of radius 70. Row 1 left: luminosity with /BC [1] (the rectangle shows whole outside the mask's
    bounding box, fades to nothing at its left edge inside it); right: alpha (the rectangle shows as a disc). Row 2 left: alpha
    with an inverting /TR (a disc-shaped hole); right: luminosity set under a 30 degree rotation (the gradient runs at 30
    degrees, the rectangle stays square; outside the rotated box /BC 0 hides it). Row 3 left: a mask turned off again by
    /SMask /None (the plain rectangle); right: a transparency group of two overlapping blue discs painted with Do under the
    luminosity mask (masked as a whole: the overlap is no darker than the rest)."""
    backdrop = (b"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 306 0] /Function << /FunctionType 2 /Domain [0 1]"
                b" /C0 [1 0.9 0.1] /C1 [0.1 0.2 0.6] /N 1 >> >>")
    gradient = (b"/Resources << /Shading << /SG << /ShadingType 2 /ColorSpace /DeviceGray /Coords [-100 0 100 0] /Function"
                b" << /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >> >> >> >>")
    states = (b"/ExtGState << /LB << /SMask << /Type /Mask /S /Luminosity /G 6 0 R /BC [1] >> >>"
              b" /L << /SMask << /Type /Mask /S /Luminosity /G 6 0 R >> >>"
              b" /A << /SMask << /Type /Mask /S /Alpha /G 7 0 R >> >>"
              b" /AT << /SMask << /Type /Mask /S /Alpha /G 7 0 R /TR 8 0 R >> >>"
              b" /N << /SMask /None >> >>")
    rect = b"1 0 0 rg -120 -100 240 200 re f"
    cells = []

    def cell(column: int, row: int, body: bytes) -> None:
        x = column * 306
        y = 792 - (row + 1) * 264
        cells.append(b"q 1 0 0 1 %d %d cm q 0 0 306 264 re W n /Sh0 sh Q 1 0 0 1 153 132 cm %s Q\n" % (x, y, body))

    cell(0, 0, b"/LB gs " + rect)
    cell(1, 0, b"/A gs " + rect)
    cell(0, 1, b"/AT gs " + rect)
    cell(1, 1, b"0.866 0.5 -0.5 0.866 0 0 cm /L gs 0.866 -0.5 0.5 0.866 0 0 cm " + rect)
    cell(0, 2, b"/L gs /N gs " + rect)
    cell(1, 2, b"/L gs /G9 Do")
    return simple_file([
        (1, catalog()),
        (2, pages([3])),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << " + states + b" /Shading << /Sh0 5 0 R >> /XObject << /G9 9 0 R >> >>")),
        (4, stream(b"", b"".join(cells))),
        (5, backdrop),
        (6, stream(b"/Type /XObject /Subtype /Form /BBox [-100 -80 100 80] /Group << /S /Transparency /CS /DeviceGray >> "
                   + gradient, b"/SG sh")),
        (7, stream(b"/Type /XObject /Subtype /Form /BBox [-100 -80 100 80] /Group << /S /Transparency >>",
                   b"0 g " + disc(0, 0, 70) + b" f")),
        (8, b"<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>"),
        (9, stream(b"/Type /XObject /Subtype /Form /BBox [-120 -100 120 100] /Group << /S /Transparency >>",
                   b"0 0 1 rg " + disc(-35, 0, 65) + b" f " + disc(35, 0, 65) + b" f")),
    ], version="1.7")


def gen_marked_content() -> bytes:
    """14.6 marked content: BMC /Artifact; BDC /P with an inline <</MCID 0>>; BDC /Span naming /P1 in the page's
    /Properties (MCID 1, Lang); MP /Pt; DP /Pt2 with an inline property list; BDC /OC naming an optional content
    group that is OFF in the default configuration (8.11.3.2: its rectangle is hidden); BDC /Span with an inline
    /ActualText (x). One text line in each of the /P and the last /Span sequences."""
    content = (b"/Artifact BMC 0 0 1 1 re f EMC\n"
               b"/P << /MCID 0 >> BDC BT /F1 12 Tf 72 700 Td (a) Tj ET EMC\n"
               b"/Span /P1 BDC 0 0 2 2 re f EMC\n"
               b"/Pt MP\n"
               b"/Pt2 << /X 1 >> DP\n"
               b"/OC /oc1 BDC 0 0 3 3 re f EMC\n"
               b"/Span << /ActualText (x) >> BDC BT /F1 12 Tf 72 680 Td (y) Tj ET EMC\n")
    return simple_file([
        (1, catalog(b" /OCProperties << /OCGs [6 0 R] /D << /OFF [6 0 R] >> >>")),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << /Font << /F1 7 0 R >> /Properties << /P1 5 0 R /oc1 6 0 R >> >>")),
        (4, stream(b"", content)),
        (5, b"<< /MCID 1 /Lang (en) >>"),
        (6, b"<< /Type /OCG /Name (Hidden layer) >>"),
        (7, HELVETICA),
    ])
# ---------------------------------------------------------------------------
# Images (clause 8.9): one masking mode or sample depth per file
# ---------------------------------------------------------------------------

def pack_samples(rows: list[list[int]], bpc: int) -> bytes:
    """8.9.3 sample layout: each row's samples (components interleaved) packed MSB-first at ``bpc`` bits, 16-bit samples
    big-endian, every row starting on a byte boundary. Padding bits are set to 1 so a reader that uses them is caught."""
    out = bytearray()
    for row in rows:
        if bpc == 16:
            out += b"".join(struct.pack(">H", v) for v in row)
            continue
        acc = 0
        nbits = 0
        for v in row:
            assert 0 <= v < (1 << bpc)
            acc = (acc << bpc) | v
            nbits += bpc
            while nbits >= 8:
                nbits -= 8
                out.append((acc >> nbits) & 0xFF)
        if nbits:
            pad = 8 - nbits
            out.append(((acc << pad) | ((1 << pad) - 1)) & 0xFF)
    return bytes(out)


def image_page(objects: list[tuple[int, bytes]], version: str = "1.7", fill: bytes = b"") -> bytes:
    """A Letter page whose resources name object 5 as the XObject ``/Im0`` and whose content paints it into a 100 x 100 square at
    (72, 600), after ``fill``; ``objects`` are object 5 and anything it refers to."""
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /Im0 5 0 R >> >>")),
        (4, stream(b"", fill + b"q 100 0 0 100 72 600 cm /Im0 Do Q")),
    ] + objects, version=version, binary=True)


def one_image(entries: bytes, data: bytes, version: str = "1.7", fill: bytes = b"") -> bytes:
    """A page painting one image XObject (object 5) with the dictionary entries ``entries`` and the data ``data``."""
    return image_page([(5, stream(b"/Type /XObject /Subtype /Image " + entries, data))], version, fill)


STENCIL_ARROW = [
    [0, 0, 0, 1, 0, 0, 0, 0],
    [0, 0, 0, 1, 1, 0, 0, 0],
    [1, 1, 1, 1, 1, 1, 0, 0],
    [1, 1, 1, 1, 1, 1, 1, 0],
    [1, 1, 1, 1, 1, 1, 0, 0],
    [0, 0, 0, 1, 1, 0, 0, 0],
    [0, 0, 0, 1, 0, 0, 0, 0],
    [0, 0, 0, 0, 0, 0, 0, 0],
]


def gen_image_stencil_mask() -> bytes:
    """8.9.6.2 stencil mask: an 8 x 8 /ImageMask true /Decode [1 0] (no ColorSpace, no BitsPerComponent) right-pointing arrow,
    painted in red: with Decode [1 0] a sample 1 paints and 0 leaves the backdrop."""
    return one_image(b"/Width 8 /Height 8 /ImageMask true /Decode [1 0]", pack_samples(STENCIL_ARROW, 1),
                     fill=b"1 0 0 rg ")


def rgb_ramp_4x4() -> list[list[int]]:
    """A 4 x 4 RGB image with every pixel distinct: R = 60 x, G = 60 y, B = 255 - 16 (4y + x)."""
    return [[c for x in range(4) for c in (60 * x, 60 * y, 255 - 16 * (4 * y + x))] for y in range(4)]


def gen_image_explicit_mask() -> bytes:
    """8.9.6.3 explicit masking: a 4 x 4 DeviceRGB 8-bit image whose /Mask is a 16 x 16 image mask (a disc of radius 7 about the
    centre; sample 0, inside, shows the image) at a different resolution."""
    disc = [[0 if (x - 7.5) ** 2 + (y - 7.5) ** 2 <= 49 else 1 for x in range(16)] for y in range(16)]
    return image_page([
        (5, stream(b"/Type /XObject /Subtype /Image /Width 4 /Height 4 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Mask 6 0 R",
                   pack_samples(rgb_ramp_4x4(), 8))),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 16 /Height 16 /ImageMask true", pack_samples(disc, 1))),
    ])


COLOR_KEY_PIXELS = [
    [(255, 0, 0), (252, 3, 1), (249, 0, 0), (255, 6, 0)],
    [(0, 0, 255), (255, 0, 0), (0, 255, 0), (250, 5, 5)],
    [(128, 128, 128), (0, 0, 0), (255, 255, 255), (251, 2, 4)],
    [(10, 20, 30), (40, 50, 60), (255, 0, 6), (250, 0, 0)],
]


def gen_image_color_key_mask() -> bytes:
    """8.9.6.4 colour key masking: a 4 x 4 DeviceRGB 8-bit image with /Mask [250 255 0 5 0 5], which masks out every pixel whose
    red is 250-255 and green and blue 0-5 (exact red, (252 3 1), (250 5 5) ...) but not (249 0 0), (255 6 0) or (255 0 6). A blue
    square is painted first, so the masked pixels show blue."""
    rows = [[c for px in row for c in px] for row in COLOR_KEY_PIXELS]
    return one_image(b"/Width 4 /Height 4 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Mask [250 255 0 5 0 5]",
                     pack_samples(rows, 8), fill=b"0 0 1 rg 72 600 100 100 re f ")


def gen_image_smask() -> bytes:
    """11.6.5.2 soft-mask image: a 4 x 4 DeviceRGB 8-bit image (Flate) whose /SMask is a 2 x 8 DeviceGray 8-bit image (Flate),
    alpha 32 y + 16 x, at a different width and height from its parent."""
    alpha = [[32 * y + 16 * x for x in range(2)] for y in range(8)]
    return image_page([
        (5, stream(b"/Type /XObject /Subtype /Image /Width 4 /Height 4 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
                   b"/SMask 6 0 R /Filter /FlateDecode", flate(pack_samples(rgb_ramp_4x4(), 8)))),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 8 "
                   b"/Filter /FlateDecode", flate(pack_samples(alpha, 8)))),
    ])


MATTE_ORIGINAL = [(10, 20, 30), (0, 128, 255), (200, 100, 50), (40, 80, 160)]
MATTE_ALPHA = [0, 64, 128, 255]


def gen_image_smask_matte() -> bytes:
    """11.6.5.2 Table 144 Matte: a 2 x 2 DeviceRGB image pre-blended against /Matte [1 1 1] with the alphas 0, 64, 128, 255 of its
    same-size SMask: c' = m + alpha (c - m), rounded to 8 bits, from the colours MATTE_ORIGINAL (the alpha 0 pixel is any colour:
    it pre-blends to the matte)."""
    blended = [[int(255 + a / 255 * (c - 255) + 0.5) for c in px] for px, a in zip(MATTE_ORIGINAL, MATTE_ALPHA)]
    rows = [blended[0] + blended[1], blended[2] + blended[3]]
    return image_page([
        (5, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask 6 0 R",
                   pack_samples(rows, 8))),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 "
                   b"/Matte [1 1 1]", pack_samples([MATTE_ALPHA[0:2], MATTE_ALPHA[2:4]], 8))),
    ])


def compare_page(first: bytes, second: bytes, image_x: int) -> bytes:
    """A Letter page of two Helvetica 12 lines at (72, 700) and a 4 x 4 RGB ramp image XObject painted 100 x 100 at
    (``image_x``, 400): one version of the pair compare-old.pdf and compare-new.pdf."""
    content = (b"BT /F1 12 Tf 14 TL 72 700 Td (" + first + b") Tj T* (" + second + b") Tj ET "
               b"q 100 0 0 100 %d 400 cm /Im0 Do Q" % image_x)
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Font << /F1 5 0 R >> /XObject << /Im0 6 0 R >> >>")),
        (4, stream(b"", content)),
        (5, HELVETICA),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 4 /Height 4 /ColorSpace /DeviceRGB /BitsPerComponent 8",
                   pack_samples(rgb_ramp_4x4(), 8))),
    ], binary=True)


def gen_compare_old() -> bytes:
    """The old version of a document pair to compare (issue #644): 14.8.2.6.2 words, 8.9.5 an image XObject. Against
    compare-new.pdf, "brown" changes to "red", "very" is deleted, "exactly" is inserted and the image moves from x = 72 to 300."""
    return compare_page(b"The quick brown fox jumps over the very lazy dog.", b"Second line stays the same.", 72)


def gen_compare_new() -> bytes:
    """The new version of compare-old.pdf: one change, one deletion and one insertion of words, and the image moved."""
    return compare_page(b"The quick red fox jumps over the lazy dog.", b"Second line stays exactly the same.", 300)


def compare_document(page_lines: list[list[bytes]]) -> bytes:
    """Letter pages of Helvetica 12 lines from (72, 700), 14 points apart, one list of lines per page: one version of the pair
    compare-original.pdf and compare-revised.pdf."""
    objects = [(1, catalog()), (3, HELVETICA)]
    kids = []
    for i, lines in enumerate(page_lines):
        num = 4 + 2 * i
        kids.append(num)
        content = b"BT /F1 12 Tf 14 TL 72 700 Td " + b" T* ".join(b"(" + line + b") Tj" for line in lines) + b" ET"
        objects.append((num, page(contents=num + 1, font=3)))
        objects.append((num + 1, stream(b"", content)))
    objects.insert(1, (2, pages(kids)))
    return simple_file(objects)


def gen_compare_original() -> bytes:
    """The original of a two-document comparison in the viewers (issue #680): 14.8.2.6.2 words on two pages. Against
    compare-revised.pdf, "delivery" is replaced by "acceptance", a paragraph is inserted after the first and a page is
    inserted between the two."""
    return compare_document([
        [b"The buyer pays the full price on delivery.", b"Payment is due within thirty days."],
        [b"Either party may end this agreement in writing."],
    ])


def gen_compare_revised() -> bytes:
    """The revision of compare-original.pdf: one word replaced, one paragraph inserted on page 1, and a new page 2."""
    return compare_document([
        [b"The buyer pays the full price on acceptance.", b"Payment is due within thirty days.",
         b"Late payments carry a fee of two percent."],
        [b"This page was added in the revision."],
        [b"Either party may end this agreement in writing."],
    ])


def gen_image_1bpc() -> bytes:
    """8.9.3 sample layout at 1 bit: a 10 x 3 DeviceGray image, 2 bytes per row with 6 padding bits (set to 1); also
    /Interpolate true (8.9.5.3) and /Intent /Perceptual (8.6.5.8)."""
    rows = [[1, 0, 0, 0, 0, 0, 0, 0, 0, 1], [0, 1, 0, 1, 0, 1, 0, 1, 0, 1], [1, 1, 1, 1, 1, 0, 0, 0, 0, 0]]
    return one_image(b"/Width 10 /Height 3 /ColorSpace /DeviceGray /BitsPerComponent 1 /Interpolate true /Intent /Perceptual",
                     pack_samples(rows, 1))


def gen_image_2bpc() -> bytes:
    """8.9.3 sample layout at 2 bits: a 5 x 2 DeviceGray image (values 0-3, gray 0, 85, 170, 255), 2 bytes per row with 6
    padding bits."""
    return one_image(b"/Width 5 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 2",
                     pack_samples([[0, 1, 2, 3, 0], [3, 3, 2, 1, 1]], 2))


INDEXED_PALETTE = bytes(v for i in range(16) for v in (i * 17, 255 - i * 17, (i * 51) % 256))


def gen_image_4bpc_indexed() -> bytes:
    """8.6.6.3 Indexed at 4 bits: a 3 x 2 image in [/Indexed /DeviceRGB 15 <48 bytes>] (default Decode [0 15]); 12 bits per row
    -> 2 bytes with 4 padding bits."""
    return one_image(b"/Width 3 /Height 2 /BitsPerComponent 4 /ColorSpace [/Indexed /DeviceRGB 15 <"
                     + INDEXED_PALETTE.hex().upper().encode() + b">]",
                     pack_samples([[0, 5, 15], [9, 1, 14]], 4))


def gen_image_16bpc() -> bytes:
    """8.9.2 16-bit components (PDF 1.5): a 3 x 2 DeviceRGB image whose samples have distinct high and low bytes (0x12FF,
    0xFF12 ...), so byte order matters."""
    rows = [[0x12FF, 0xFF12, 0x0001, 0x8000, 0x7FFF, 0xFFFF, 0x0000, 0x1234, 0xABCD],
            [0xFFFF, 0x0000, 0x00FF, 0xFF00, 0x4321, 0x8001, 0x0F0F, 0xF0F0, 0x5555]]
    return one_image(b"/Width 3 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 16", pack_samples(rows, 16), version="1.5")


def gen_image_decode_inverted() -> bytes:
    """8.9.5.2 Table 88 Decode: a 4 x 1 DeviceGray 8-bit ramp 0, 85, 170, 255 with /Decode [1 0], which reverses it."""
    return one_image(b"/Width 4 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Decode [1 0]", bytes([0, 85, 170, 255]))


def gen_image_alternates() -> bytes:
    """8.9.5.4 Table 89 alternate images and the selection algorithm, with 8.11.3.3 optional content. One 200 x 200 page, four
    cells, each a 1 x 1 DeviceRGB image XObject painted 80 x 80 (named by colour below). Groups: Screen (ON) and Hidden (OFF in D).
    Top left /Im1: red base, Alternates [green DefaultForPrinting]: red on screen, green when printed (rule d). Top right /Im2:
    blue base with /OC Screen, Alternates [yellow DefaultForPrinting]: the base OC is visible, so blue for both (rules a, b).
    Bottom left /Im3: red base with /OC Hidden, Alternates [magenta /OC Hidden, cyan]: the first visible alternate, cyan, for both
    (rule c). Bottom right /Im4: grey base, Alternates [black DefaultForPrinting /OC Hidden]: grey on screen, nothing printed
    (rule d, the selected alternate's OC is processed). PDF 1.5."""
    def rgb(r: int, g: int, b: int, extra: bytes = b"") -> bytes:
        return stream(b"/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8" + extra,
                      bytes([r, g, b]))
    content = (b"q 80 0 0 80 10 110 cm /Im1 Do Q\n"
               b"q 80 0 0 80 110 110 cm /Im2 Do Q\n"
               b"q 80 0 0 80 10 10 cm /Im3 Do Q\n"
               b"q 80 0 0 80 110 10 cm /Im4 Do Q\n")
    return simple_file([
        (1, catalog(b" /OCProperties << /OCGs [5 0 R 6 0 R] /D << /OFF [6 0 R] >> >>")),
        (2, pages()),
        (3, page(mediabox=b"[0 0 200 200]", contents=4, resources=False,
                 extra=b" /Resources << /XObject << /Im1 7 0 R /Im2 9 0 R /Im3 11 0 R /Im4 14 0 R >> >>")),
        (4, stream(b"", content)),
        (5, b"<< /Type /OCG /Name (Screen) >>"),
        (6, b"<< /Type /OCG /Name (Hidden) >>"),
        (7, rgb(255, 0, 0, b" /Alternates [<< /Image 8 0 R /DefaultForPrinting true >>]")),
        (8, rgb(0, 255, 0)),
        (9, rgb(0, 0, 255, b" /OC 5 0 R /Alternates [<< /Image 10 0 R /DefaultForPrinting true >>]")),
        (10, rgb(255, 255, 0)),
        (11, rgb(255, 0, 0, b" /OC 6 0 R /Alternates [<< /Image 12 0 R /OC 6 0 R >> << /Image 13 0 R >>]")),
        (12, rgb(255, 0, 255)),
        (13, rgb(0, 255, 255)),
        (14, rgb(128, 128, 128, b" /Alternates [<< /Image 15 0 R /DefaultForPrinting true /OC 6 0 R >>]")),
        (15, rgb(0, 0, 0)),
    ], version="1.5", binary=True)


INLINE_FILTERS_SAMPLES = bytes(range(0, 240, 5))


def gen_inline_image_filters() -> bytes:
    """8.9.7 Tables 91-92 abbreviations: an inline 4 x 4 RGB 8-bit image with /F [/AHx /Fl], /DP [null null], /I true
    (Interpolate), /D [1 0 1 0 1 0] and the PDF 2.0 /L (the length of the ASCII hex data, its '>' included). PDF 2.0."""
    data = asciihex_encode(flate(INLINE_FILTERS_SAMPLES))
    content = (b"q 100 0 0 100 72 600 cm BI /W 4 /H 4 /BPC 8 /CS /RGB /F [/AHx /Fl] /DP [null null] /I true "
               b"/D [1 0 1 0 1 0] /L %d ID " % len(data) + data + b" EI Q")
    id0 = file_id("inline-image-filters").hex().encode()
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4)),
        (4, stream(b"", content)),
    ], version="2.0", binary=True, trailer_extra=b" /ID [<%s> <%s>]" % (id0, id0))


INLINE_EI_SAMPLES = b"\nEI Q \n "


def gen_inline_image_ei_in_data() -> bytes:
    """8.9.7: an unfiltered inline 8 x 1 DeviceGray image without /L whose data contains "EI Q" between white-space; only the
    computed data length (W x H x BPC / 8) finds the real EI."""
    content = b"q 100 0 0 10 72 600 cm BI /W 8 /H 1 /CS /G /BPC 8 ID " + INLINE_EI_SAMPLES + b" EI Q"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4)),
        (4, stream(b"", content)),
    ], binary=True)


# ---------------------------------------------------------------------------
# JPEG 2000 (clause 7.4.9; ITU-T T.800 | ISO/IEC 15444-1): a minimal lossless encoder, the inverse of the reader's
# decoding path: DC level shift, reversible colour transform, 5/3 wavelet, EBCOT tier-1 with the MQ coder, one layer,
# one tile, one precinct, one code-block per sub-band, LRCP packets, and the JP2 boxes around the codestream.
# ---------------------------------------------------------------------------

# T.800 Table C.2: (Qe, NMPS, NLPS, SWITCH) per state.
MQ_STATES = [
    (0x5601, 1, 1, 1), (0x3401, 2, 6, 0), (0x1801, 3, 9, 0), (0x0AC1, 4, 12, 0), (0x0521, 5, 29, 0), (0x0221, 38, 33, 0),
    (0x5601, 7, 6, 1), (0x5401, 8, 14, 0), (0x4801, 9, 14, 0), (0x3801, 10, 14, 0), (0x3001, 11, 17, 0), (0x2401, 12, 18, 0),
    (0x1C01, 13, 20, 0), (0x1601, 29, 21, 0), (0x5601, 15, 14, 1), (0x5401, 16, 14, 0), (0x5101, 17, 15, 0), (0x4801, 18, 16, 0),
    (0x3801, 19, 17, 0), (0x3401, 20, 18, 0), (0x3001, 21, 19, 0), (0x2801, 22, 19, 0), (0x2401, 23, 20, 0), (0x2201, 24, 21, 0),
    (0x1C01, 25, 22, 0), (0x1801, 26, 23, 0), (0x1601, 27, 24, 0), (0x1401, 28, 25, 0), (0x1201, 29, 26, 0), (0x1101, 30, 27, 0),
    (0x0AC1, 31, 28, 0), (0x09C1, 32, 29, 0), (0x08A1, 33, 30, 0), (0x0521, 34, 31, 0), (0x0441, 35, 32, 0), (0x02A1, 36, 33, 0),
    (0x0221, 37, 34, 0), (0x0141, 38, 35, 0), (0x0111, 39, 36, 0), (0x0085, 40, 37, 0), (0x0049, 41, 38, 0), (0x0025, 42, 39, 0),
    (0x0015, 43, 40, 0), (0x0009, 44, 41, 0), (0x0005, 45, 42, 0), (0x0001, 45, 43, 0), (0x5601, 46, 46, 0),
]


class MqEncoder:
    """T.800 C.2: INITENC, ENCODE (CODEMPS, CODELPS), RENORME, BYTEOUT and FLUSH (with SETBITS), software conventions."""

    def __init__(self) -> None:
        self.a = 0x8000
        self.c = 0
        self.ct = 12
        self.out = bytearray([0])  # out[0] is the byte before the first one (BP = BPST - 1)

    def encode(self, cx: list[int], label: int, d: int) -> None:
        state, mps = cx[label] >> 1, cx[label] & 1
        qe, nmps, nlps, switch = MQ_STATES[state]
        self.a -= qe
        if d == mps:
            if self.a & 0x8000:
                self.c += qe
                return
            if self.a < qe:
                self.a = qe
            else:
                self.c += qe
            cx[label] = (nmps << 1) | mps
        else:
            if self.a < qe:
                self.c += qe
            else:
                self.a = qe
            cx[label] = (nlps << 1) | (mps ^ switch)
        while True:
            self.a = (self.a << 1) & 0xFFFF
            self.c = (self.c << 1) & 0xFFFFFFFF
            self.ct -= 1
            if self.ct == 0:
                self._byte_out()
            if self.a & 0x8000:
                break

    def _byte_out(self) -> None:
        if self.out[-1] == 0xFF:
            self.out.append((self.c >> 20) & 0xFF)
            self.c &= 0xFFFFF
            self.ct = 7
        elif not self.c & 0x8000000:
            self.out.append((self.c >> 19) & 0xFF)
            self.c &= 0x7FFFF
            self.ct = 8
        else:
            self.out[-1] += 1
            if self.out[-1] == 0xFF:
                self.c &= 0x7FFFFFF
                self.out.append((self.c >> 20) & 0xFF)
                self.c &= 0xFFFFF
                self.ct = 7
            else:
                self.out.append((self.c >> 19) & 0xFF)
                self.c &= 0x7FFFF
                self.ct = 8

    def flush(self) -> bytes:
        temp = self.c + self.a
        self.c |= 0xFFFF
        if self.c >= temp:
            self.c -= 0x8000
        self.c = (self.c << self.ct) & 0xFFFFFFFF
        self._byte_out()
        self.c = (self.c << self.ct) & 0xFFFFFFFF
        self._byte_out()
        data = bytes(self.out[1:])
        return data[:-1] if data.endswith(b"\xff") else data  # D.4.1: a codeword segment never ends with 0xFF


def _j2k_zc_context(orientation: int, h: int, v: int, d: int) -> int:
    """T.800 Table D.1."""
    if orientation == 3:
        hv = h + v
        if d >= 3:
            return 8
        if d == 2:
            return 7 if hv >= 1 else 6
        if d == 1:
            return 5 if hv >= 2 else 4 if hv == 1 else 3
        return 2 if hv >= 2 else hv
    if orientation == 1:
        h, v = v, h
    if h == 2:
        return 8
    if h == 1:
        return 7 if v >= 1 else 6 if d >= 1 else 5
    return 4 if v == 2 else 3 if v == 1 else 2 if d >= 2 else d


# T.800 Tables D.2 and D.3: (H, V) -> (context label, XOR bit).
J2K_SIGN = {(1, 1): (13, 0), (1, 0): (12, 0), (1, -1): (11, 0), (0, 1): (10, 0), (0, 0): (9, 0),
            (0, -1): (10, 1), (-1, 1): (11, 1), (-1, 0): (12, 1), (-1, -1): (13, 1)}


def j2k_encode_block(coefficients: list[list[int]], orientation: int, mb: int) -> tuple[int, int, bytes]:
    """T.800 Annex D: every coding pass of one code-block (no style bits), one codeword segment. Returns (P, passes, bytes);
    P = Mb when every coefficient is zero (the code-block is then never included)."""
    h = len(coefficients)
    w = len(coefficients[0]) if h else 0
    mag = [[abs(v) for v in row] for row in coefficients]
    neg = [[v < 0 for v in row] for row in coefficients]
    top = max((m for row in mag for m in row), default=0).bit_length()
    assert top <= mb, "a coefficient needs more than Mb magnitude bit-planes"
    if top == 0:
        return mb, 0, b""
    sig = [[False] * w for _ in range(h)]
    visited = [[False] * w for _ in range(h)]
    refined = [[False] * w for _ in range(h)]
    cx = [0] * 19
    cx[0], cx[17], cx[18] = 4 << 1, 3 << 1, 46 << 1  # Table D.7
    mq = MqEncoder()

    def s(y: int, x: int) -> int:
        return 1 if 0 <= y < h and 0 <= x < w and sig[y][x] else 0

    def zc(y: int, x: int) -> int:
        return _j2k_zc_context(orientation, s(y, x - 1) + s(y, x + 1), s(y - 1, x) + s(y + 1, x),
                               s(y - 1, x - 1) + s(y - 1, x + 1) + s(y + 1, x - 1) + s(y + 1, x + 1))

    def contribution(y: int, x: int) -> int:
        return 0 if not s(y, x) else (-1 if neg[y][x] else 1)

    def code_sign(y: int, x: int) -> None:
        hc = max(-1, min(1, contribution(y, x - 1) + contribution(y, x + 1)))
        vc = max(-1, min(1, contribution(y - 1, x) + contribution(y + 1, x)))
        label, xor = J2K_SIGN[(hc, vc)]
        mq.encode(cx, label, (1 if neg[y][x] else 0) ^ xor)

    def bit(y: int, x: int, p: int) -> int:
        return (mag[y][x] >> p) & 1

    def scan():
        for y0 in range(0, h, 4):
            for x in range(w):
                for y in range(y0, min(y0 + 4, h)):
                    yield y, x

    passes = 0
    for p in range(top - 1, -1, -1):
        if p != top - 1:
            for y, x in scan():  # D.3.1 significance propagation
                if not sig[y][x] and zc(y, x):
                    visited[y][x] = True
                    mq.encode(cx, zc(y, x), bit(y, x, p))
                    if bit(y, x, p):
                        code_sign(y, x)
                        sig[y][x] = True
            for y, x in scan():  # D.3.3 magnitude refinement
                if sig[y][x] and not visited[y][x]:
                    if refined[y][x]:
                        label = 16
                    else:
                        label = 15 if any(s(y + dy, x + dx) for dy in (-1, 0, 1) for dx in (-1, 0, 1) if dy or dx) else 14
                    mq.encode(cx, label, bit(y, x, p))
                    refined[y][x] = True
            passes += 2
        for y0 in range(0, h, 4):  # D.3.4 cleanup
            for x in range(w):
                y = y0
                rows = range(y0, min(y0 + 4, h))
                if len(rows) == 4 and all(not sig[r][x] and not visited[r][x] and zc(r, x) == 0 for r in rows):
                    first = next((r for r in rows if bit(r, x, p)), None)
                    if first is None:
                        mq.encode(cx, 17, 0)
                        continue
                    mq.encode(cx, 17, 1)
                    mq.encode(cx, 18, (first - y0) >> 1)
                    mq.encode(cx, 18, (first - y0) & 1)
                    code_sign(first, x)
                    sig[first][x] = True
                    y = first + 1
                for r in range(y, min(y0 + 4, h)):
                    if not sig[r][x] and not visited[r][x]:
                        mq.encode(cx, zc(r, x), bit(r, x, p))
                        if bit(r, x, p):
                            code_sign(r, x)
                            sig[r][x] = True
        passes += 1
        visited = [[False] * w for _ in range(h)]
    return mb - top, passes, mq.flush()


def _pseo(i: int, n: int) -> int:
    """T.800 F-4 for a signal starting at 0: the mirrored index of ``i``."""
    if n == 1:
        return 0
    period = 2 * (n - 1)
    i %= period
    return min(i, period - i)


def j2k_forward_53(x: list[int]) -> list[int]:
    """T.800 F.4.8.2 (F-9, F-10 as corrected in T.800 (2019)): the 5/3 forward lifting of a signal starting at index 0."""
    n = len(x)
    if n == 1:
        return list(x)
    y = list(x)
    for k in range(1, n, 2):
        y[k] = x[k] - ((x[_pseo(k - 1, n)] + x[_pseo(k + 1, n)]) >> 1)
    for k in range(0, n, 2):
        y[k] = x[k] + ((y[_pseo(k - 1, n)] + y[_pseo(k + 1, n)] + 2) >> 2)
    return y


def j2k_bands(samples: list[list[int]], levels: int) -> list[tuple[int, int, list[list[int]]]]:
    """T.800 F.4 (FDWT with origin 0): the sub-bands as (orientation, decomposition level, rows), in the codestream's order
    (LL, then HL, LH, HH from the lowest resolution up)."""
    a = [list(row) for row in samples]
    h, w = len(a), len(a[0])
    found = []
    for level in range(1, levels + 1):
        for x in range(w):  # VER_SD
            col = j2k_forward_53([a[y][x] for y in range(h)])
            for y in range(h):
                a[y][x] = col[y]
        for y in range(h):  # HOR_SD
            a[y][:w] = j2k_forward_53(a[y][:w])
        lw, lh = (w + 1) // 2, (h + 1) // 2
        found.append((level, [
            (1, [[a[y][x] for x in range(1, w, 2)] for y in range(0, h, 2)]),
            (2, [[a[y][x] for x in range(0, w, 2)] for y in range(1, h, 2)]),
            (3, [[a[y][x] for x in range(1, w, 2)] for y in range(1, h, 2)])]))
        low = [[a[y][x] for x in range(0, w, 2)] for y in range(0, h, 2)]
        for y in range(lh):
            a[y][:lw] = low[y]
        w, h = lw, lh
    bands = [(0, levels, [row[:w] for row in a[:h]])]
    for level, details in reversed(found):
        bands += [(orientation, level, rows) for orientation, rows in details]
    return bands


class _BitWriter:
    """T.800 B.10.1: packet header bits, MSB first, a stuffed 0 bit after every 0xFF byte."""

    def __init__(self) -> None:
        self.out = bytearray()
        self.acc = 0
        self.n = 0

    def bits(self, value: int, count: int) -> None:
        for i in range(count - 1, -1, -1):
            self.acc = (self.acc << 1) | ((value >> i) & 1)
            self.n += 1
            if self.n == (7 if self.out and self.out[-1] == 0xFF else 8):
                self.out.append(self.acc)
                self.acc = self.n = 0

    def finish(self) -> bytes:
        if self.n:
            self.bits(0, (7 if self.out and self.out[-1] == 0xFF else 8) - self.n)
        if self.out and self.out[-1] == 0xFF:
            self.out.append(0)
        return bytes(self.out)


def _j2k_passes(w: _BitWriter, n: int) -> None:
    """T.800 Table B.4."""
    if n == 1:
        w.bits(0, 1)
    elif n == 2:
        w.bits(0b10, 2)
    elif n <= 5:
        w.bits(0b1100 | (n - 3), 4)
    elif n <= 36:
        w.bits(0b1111, 4)
        w.bits(n - 6, 5)
    else:
        w.bits(0b111111111, 9)
        w.bits(n - 37, 7)


def j2k_codestream(components: list[list[list[int]]], depth: int, levels: int, mct: bool, guard: int = 2,
                   separations: list[tuple[int, int]] | None = None) -> bytes:
    """A lossless codestream (T.800 Annex A) of unsigned ``depth``-bit components: one tile, LRCP, one layer, 64 x 64
    code-blocks (each sub-band one code-block), no precincts, quantization style 0 with exponent depth + log2(gain).
    ``separations`` gives each component's (XRsiz, YRsiz) (A.5.1); component 0 is then full size and component i holds
    ceil(width / XRsiz) x ceil(height / YRsiz) samples (B-2 with origin 0)."""
    separations = separations or [(1, 1)] * len(components)
    height, width = len(components[0]), len(components[0][0])
    shifted = [[[v - (1 << (depth - 1)) for v in row] for row in comp] for comp in components]
    if mct:  # T.800 G.2.1 forward RCT
        r, g, b = shifted[:3]
        shifted[:3] = [[[(r[y][x] + 2 * g[y][x] + b[y][x]) >> 2 for x in range(width)] for y in range(height)],
                       [[b[y][x] - g[y][x] for x in range(width)] for y in range(height)],
                       [[r[y][x] - g[y][x] for x in range(width)] for y in range(height)]]
    gain = [0, 1, 1, 2]
    exponents = [depth + gain[o] for o, _, _ in j2k_bands(shifted[0], levels)]
    data = bytearray()
    per_component = [j2k_bands(comp, levels) for comp in shifted]
    for res in range(levels + 1):
        for bands in per_component:
            chosen = bands[:1] if res == 0 else bands[1 + 3 * (res - 1):4 + 3 * (res - 1)]
            w = _BitWriter()
            w.bits(1, 1)
            bodies = []
            for orientation, _, rows in chosen:
                mb = guard + depth + gain[orientation] - 1
                if not rows or not rows[0]:
                    continue
                zero, passes, body = j2k_encode_block(rows, orientation, mb)
                if passes == 0:
                    w.bits(0, 1)
                    continue
                w.bits(1, 1)
                w.bits(1, zero + 1)  # tag tree of one node: P zeros, then a one
                _j2k_passes(w, passes)
                lblock, extra = 3, passes.bit_length() - 1
                while len(body) >= 1 << (lblock + extra):
                    w.bits(1, 1)
                    lblock += 1
                w.bits(0, 1)
                w.bits(len(body), lblock + extra)
                bodies.append(body)
            data += w.finish() + b"".join(bodies)
    siz = struct.pack(">HIIIIIIIIH", 0, width, height, 0, 0, width, height, 0, 0, len(components))
    siz += b"".join(bytes([depth - 1, dx, dy]) for dx, dy in separations)
    cod = bytes([0, 0]) + struct.pack(">H", 1) + bytes([1 if mct else 0, levels, 4, 4, 0, 1])
    qcd = bytes([guard << 5]) + bytes(e << 3 for e in exponents)

    def segment(marker: int, body: bytes) -> bytes:
        return struct.pack(">HH", marker, len(body) + 2) + body

    tile_header = struct.pack(">HHHIBB", 0xFF90, 10, 0, 14 + len(data), 0, 1) + b"\xff\x93"
    return (b"\xff\x4f" + segment(0xFF51, siz) + segment(0xFF5C, qcd) + segment(0xFF52, cod)
            + tile_header + bytes(data) + b"\xff\xd9")


def jp2_box(kind: bytes, body: bytes) -> bytes:
    """T.800 I.4: a box of LBox, TBox and its contents."""
    return struct.pack(">I", len(body) + 8) + kind + body


def jp2_file(codestream: bytes, width: int, height: int, components: int, depth: int, enumerated: int,
             header_boxes: bytes = b"") -> bytes:
    """T.800 Annex I: signature, File Type ('jp2 '), JP2 Header (Image Header, Colour Specification with an enumerated colour
    space, then ``header_boxes``) and Contiguous Codestream boxes."""
    ihdr = struct.pack(">IIHBBBB", height, width, components, depth - 1, 7, 0, 0)
    colr = bytes([1, 0, 0]) + struct.pack(">I", enumerated)
    return (jp2_box(b"jP  ", b"\r\n\x87\n") + jp2_box(b"ftyp", b"jp2 " + struct.pack(">I", 0) + b"jp2 ")
            + jp2_box(b"jp2h", jp2_box(b"ihdr", ihdr) + jp2_box(b"colr", colr) + header_boxes) + jp2_box(b"jp2c", codestream))


def jpx_sample(x: int, y: int, c: int) -> int:
    """The 8-bit source image of jpx-lossless.pdf (the same formula as JpxSamples.Sample in the tests)."""
    return (x * 3 + y * 5 + c * 40 + ((x * x + 3 * y * y + 7 * x * y + 11 * c) % 23)) & 0xFF


def gen_jpx_subsampled() -> bytes:
    """7.4.9 JPXDecode with sub-sampled components (ITU-T T.800 A.5.1 XRsiz/YRsiz, B.2, G.4): a 21 x 15 8-bit image of three
    components, the second and third at half resolution both ways (11 x 8 samples each), coded losslessly (5/3, two levels, no
    component transformation) in a JP2 file with enumerated sRGB. /ColorSpace /DeviceRGB: a reader replicates each sub-sampled
    sample over the 2 x 2 image samples it covers, so the image's channel c at (x, y) is jpx_sample(x // XRsiz, y // YRsiz, c)."""
    width, height = 21, 15
    separations = [(1, 1), (2, 2), (2, 2)]
    comps = [[[jpx_sample(x, y, c) for x in range(-(-width // dx))] for y in range(-(-height // dy))]
             for c, (dx, dy) in enumerate(separations)]
    data = jp2_file(j2k_codestream(comps, 8, 2, mct=False, separations=separations), width, height, 3, 8, 16)
    return one_image(b"/Width 21 /Height 15 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /JPXDecode", data,
                     version="1.5")


def gen_jpx_smask_in_data() -> bytes:
    """7.4.9 JPXDecode with an opacity channel, 8.9.5.1 Table 87 SMaskInData 1, 11.6.5.3: a 15 x 11 8-bit image of four
    components coded losslessly (RCT on the first three, two levels of the 5/3 wavelet) in a JP2 file with enumerated sRGB and a
    Channel Definition box (T.800 I.5.3.6): channels 0-2 colour (Typ 0) for colours 1-3, channel 3 opacity (Typ 1) for the whole
    image (Asoc 0). The image dictionary has no ColorSpace (the JP2 colour box gives sRGB) and SMaskInData 1, so a reader takes
    the opacity channel as the image's soft mask: colour c at (x, y) is jpx_sample(x, y, c), opacity jpx_sample(x, y, 3)."""
    width, height = 15, 11
    comps = [[[jpx_sample(x, y, c) for x in range(width)] for y in range(height)] for c in range(4)]
    cdef = struct.pack(">H", 4) + b"".join(struct.pack(">HHH", channel, typ, asoc)
                                           for channel, typ, asoc in [(0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0)])
    data = jp2_file(j2k_codestream(comps, 8, 2, mct=True), width, height, 4, 8, 16, jp2_box(b"cdef", cdef))
    return one_image(b"/Width 15 /Height 11 /SMaskInData 1 /Filter /JPXDecode", data, version="1.5")


def gen_image_oversampled() -> bytes:
    """8.9.5.3 reduction and 8.9.4 placement (issue #625): a 1200 x 1200 DeviceRGB 8-bit image (Flate) painted into a 72 x 72
    point square, so 1200 pixels per inch at its only placement: what the save-time image pass resamples. Red ramps left to right,
    green top to bottom, blue is 128."""
    rows = bytearray()
    previous = bytes(3600)
    for y in range(1200):
        green = y * 255 // 1199
        row = bytes(b for x in range(1200) for b in (x * 255 // 1199, green, 128))
        # PNG filter type 2 (Up) on every row: the data is Predictor 15 Flate as a PDF writer makes it, and small.
        rows.append(2)
        rows += bytes((a - b) & 0xFF for a, b in zip(row, previous))
        previous = row
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /Im0 5 0 R >> >>")),
        (4, stream(b"", b"q 72 0 0 72 72 600 cm /Im0 Do Q")),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 1200 /Height 1200 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
                   b"/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns 1200 >>",
                   flate(bytes(rows)))),
    ], binary=True)


def gen_jpx_lossless() -> bytes:
    """7.4.9 JPXDecode: a 17 x 13 8-bit RGB image in a JP2 file (enumerated sRGB), coded losslessly: RCT, two levels of the
    5/3 wavelet, one tile, one layer, LRCP. The dictionary's ColorSpace DeviceRGB wins over the file's colour box and its
    BitsPerComponent is ignored (Table 87). Odd sizes exercise the symmetric extension at both parities."""
    width, height = 17, 13
    comps = [[[jpx_sample(x, y, c) for x in range(width)] for y in range(height)] for c in range(3)]
    data = jp2_file(j2k_codestream(comps, 8, 2, mct=True), width, height, 3, 8, 16)
    return one_image(b"/Width 17 /Height 13 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /JPXDecode", data,
                     version="1.5")


def gen_jpx_fragmented() -> bytes:
    """7.4.9 JPXDecode of a fragmented codestream (ISO/IEC 15444-2 fragment table box 'ftbl' holding a fragment list box 'flst':
    NF, then OFF (8 bytes, from the start of the file), LEN (4) and DR (2, 0 = this file) per fragment). The codestream of
    jpx-lossless.pdf (same 17 x 13 image, same /ColorSpace /DeviceRGB) is cut in three pieces; each piece sits in a 'free' box
    after the JP2 Header box, stored in the order last, first, middle, and the fragment list names them in codestream order. There
    is no 'jp2c' box. A reader that reassembles the fragments decodes exactly the samples of jpx-lossless.pdf."""
    width, height = 17, 13
    comps = [[[jpx_sample(x, y, c) for x in range(width)] for y in range(height)] for c in range(3)]
    codestream = j2k_codestream(comps, 8, 2, mct=True)
    whole = jp2_file(codestream, width, height, 3, 8, 16)
    prefix = whole[:len(whole) - (8 + len(codestream))]  # signature, ftyp and jp2h
    cuts = [0, len(codestream) // 3, 2 * len(codestream) // 3, len(codestream)]
    pieces = [codestream[a:b] for a, b in zip(cuts, cuts[1:])]
    stored, offsets = prefix, {}
    for index in (2, 0, 1):
        offsets[index] = len(stored) + 8
        stored += jp2_box(b"free", pieces[index])
    flst = struct.pack(">H", len(pieces)) + b"".join(struct.pack(">QIH", offsets[i], len(pieces[i]), 0)
                                                    for i in range(len(pieces)))
    data = stored + jp2_box(b"ftbl", jp2_box(b"flst", flst))
    return one_image(b"/Width 17 /Height 13 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /JPXDecode", data,
                     version="1.5")


def type3_font(scale: int, char_procs: int, resources: int, tounicode: int) -> bytes:
    """9.6.4 Table 110 Type 3 font dictionary for gen_text_type3(): glyph space is 1000/``scale`` units per em, so the
    FontMatrix is ``scale``/1000 and every width and coordinate is divided by ``scale``."""
    unit = 1000 // scale
    return (b"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 %d %d] /FontMatrix [%s 0 0 %s 0 0]"
            b" /CharProcs << /square %d 0 R /triangle %d 0 R /bitmap %d 0 R >>"
            b" /Encoding << /Type /Encoding /Differences [97 /square /triangle /bitmap] >>"
            b" /FirstChar 97 /LastChar 99 /Widths [%d %d %d] /Resources << /XObject << /Fm0 %d 0 R >> >>"
            b" /ToUnicode %d 0 R >>"
            % (750 // scale, 750 // scale, (b"0.001" if scale == 1 else b"0.01"), (b"0.001" if scale == 1 else b"0.01"),
               char_procs, char_procs + 1, char_procs + 2, unit, unit, unit, resources, tounicode))


def type3_glyphs(scale: int) -> list[bytes]:
    """The square (d1), triangle (d0) and bitmap (d1) glyph descriptions of gen_text_type3(), in a glyph space of
    1000/``scale`` units per em. Numbers are written as integers or with one decimal, exactly."""
    def n(value: float) -> bytes:
        value = value / scale
        return (b"%d" % value) if value == int(value) else (b"%.1f" % value)
    square = b"%s 0 0 0 %s %s d1 0 1 0 rg 0 0 %s %s re f /Fm0 Do" % (n(1000), n(750), n(750), n(750), n(750))
    triangle = b"%s 0 d0 1 0 0 rg 0 0 m %s %s l %s 0 l f" % (n(1000), n(375), n(750), n(750))
    bitmap = (b"%s 0 0 0 %s %s d1 q %s 0 0 %s 0 0 cm BI /W 8 /H 1 /IM true /F /AHx ID AA> EI"
              b" BI /W 1 /H 1 /CS /G /BPC 8 /F /AHx ID 00> EI Q" % (n(1000), n(750), n(750), n(750), n(750)))
    return [square, triangle, bitmap]


def gen_text_type3() -> bytes:
    """9.6.4 Type 3 fonts (Tables 110, 111), 8.6.8 (d1 colour restriction), 9.2.4 (FontMatrix), 7.8.3 (font Resources).
    Two fonts with the same three glyphs: T3a in a 1000-unit glyph space (FontMatrix 0.001), T3b in a 100-unit one
    (FontMatrix 0.01, every number divided by 10), so both render identically. Glyph a (square, d1) sets 0 1 0 rg (ignored)
    and paints its font's own form /Fm0, whose 1 0 0 rg is ignored too (8.6.8: the restriction holds in every stream the
    glyph invokes); glyph b (triangle, d0) paints red; glyph c (bitmap, d1) paints an 8x1 inline image mask and a 1x1
    DeviceGray inline image (ignored in d1). The page defines a different /Fm0 (a page-sized square) that the glyphs must
    not find. The page fills blue, shows (abc) in T3a 24 pt at (72, 700) and in T3b 24 pt at (72, 650). A ToUnicode CMap
    maps 97-99 to U+25A0, U+25B2, U+25CF."""
    content = b"0 0 1 rg BT /T3a 24 Tf 72 700 Td (abc) Tj ET BT /T3b 24 Tf 72 650 Td (abc) Tj ET\n"
    tounicode = to_unicode(b"1 begincodespacerange\n<00> <FF>\nendcodespacerange\n",
                           b"3 beginbfchar\n<61> <25A0>\n<62> <25B2>\n<63> <25CF>\nendbfchar\n")
    a_square, a_triangle, a_bitmap = type3_glyphs(1)
    b_square, b_triangle, b_bitmap = type3_glyphs(10)
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False,
                 extra=b" /Resources << /Font << /T3a 5 0 R /T3b 6 0 R >> /XObject << /Fm0 16 0 R >> >>")),
        (4, stream(b"", content)),
        (5, type3_font(1, 7, 10, 15)),
        (6, type3_font(10, 11, 14, 15)),
        (7, stream(b"", a_square)),
        (8, stream(b"", a_triangle)),
        (9, stream(b"", a_bitmap)),
        (10, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 750 750]", b"1 0 0 rg 100 100 200 200 re f")),
        (11, stream(b"", b_square)),
        (12, stream(b"", b_triangle)),
        (13, stream(b"", b_bitmap)),
        (14, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 75 75]", b"1 0 0 rg 10 10 20 20 re f")),
        (15, tounicode),
        (16, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 612 792]", b"0 g 0 0 612 792 re f")),
    ])


def gen_text_type3_recursive() -> bytes:
    """9.6.4: a Type 3 font (FontMatrix 0.001, no Resources: names resolve in the page's) whose glyph r shows text
    without Tf, so in the inherited current font, which is the font itself: (a) runs glyph a (legal: another glyph of
    the same font), (r) would run glyph r inside itself (refused, ContentType3GlyphRecursion). Glyph n has no d0 or d1
    (Table 111: it shall be the first operator; ContentType3GlyphMetricsMissing, run as d0). The page shows (arn) at
    24 pt from (72, 700)."""
    content = b"BT /T3 24 Tf 72 700 Td (arn) Tj ET\n"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /Font << /T3 5 0 R >> >>")),
        (4, stream(b"", content)),
        (5, b"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1000 1000] /FontMatrix [0.001 0 0 0.001 0 0]"
            b" /CharProcs << /a 6 0 R /r 7 0 R /n 8 0 R >> /Encoding << /Type /Encoding /Differences [97 /a 110 /n 114 /r] >>"
            b" /FirstChar 97 /LastChar 114 /Widths [1000 0 0 0 0 0 0 0 0 0 0 0 0 1000 0 0 0 1000] >>"),
        (6, stream(b"", b"1000 0 0 0 1000 1000 d1 0 0 1000 1000 re f")),
        (7, stream(b"", b"1000 0 d0 BT (ar) Tj ET")),
        (8, stream(b"", b"0 0 500 500 re f")),
    ])


# ---------------------------------------------------------------------------
# CCITT fax images (clause 7.4.6; ITU-T T.4 clause 4, T.6 clause 2): one mode or framing per file. The decoded samples are
# ccitt_pack(ccitt_sample_bitmap(w, h)), which the C# twin CcittEncoder.SampleBitmap / Pack reproduces for the tests.
# ---------------------------------------------------------------------------

# T.4 Table 2 (terminating 0-63) and Table 3a (make-up 64-1728) code words, white and black; Table 3b (1792-2560, both).
CCITT_WHITE_TERM = (
    "00110101 000111 0111 1000 1011 1100 1110 1111 10011 10100 00111 01000 001000 000011 110100 110101 101010 101011 "
    "0100111 0001100 0001000 0010111 0000011 0000100 0101000 0101011 0010011 0100100 0011000 00000010 00000011 00011010 "
    "00011011 00010010 00010011 00010100 00010101 00010110 00010111 00101000 00101001 00101010 00101011 00101100 00101101 "
    "00000100 00000101 00001010 00001011 01010010 01010011 01010100 01010101 00100100 00100101 01011000 01011001 01011010 "
    "01011011 01001010 01001011 00110010 00110011 00110100").split()
CCITT_BLACK_TERM = (
    "0000110111 010 11 10 011 0011 0010 00011 000101 000100 0000100 0000101 0000111 00000100 00000111 000011000 0000010111 "
    "0000011000 0000001000 00001100111 00001101000 00001101100 00000110111 00000101000 00000010111 00000011000 000011001010 "
    "000011001011 000011001100 000011001101 000001101000 000001101001 000001101010 000001101011 000011010010 000011010011 "
    "000011010100 000011010101 000011010110 000011010111 000001101100 000001101101 000011011010 000011011011 000001010100 "
    "000001010101 000001010110 000001010111 000001100100 000001100101 000001010010 000001010011 000000100100 000000110111 "
    "000000111000 000000100111 000000101000 000001011000 000001011001 000000101011 000000101100 000001011010 000001100110 "
    "000001100111").split()
CCITT_WHITE_MAKEUP = (
    "11011 10010 010111 0110111 00110110 00110111 01100100 01100101 01101000 01100111 011001100 011001101 011010010 "
    "011010011 011010100 011010101 011010110 011010111 011011000 011011001 011011010 011011011 010011000 010011001 010011010 "
    "011000 010011011").split()
CCITT_BLACK_MAKEUP = (
    "0000001111 000011001000 000011001001 000001011011 000000110011 000000110100 000000110101 0000001101100 0000001101101 "
    "0000001001010 0000001001011 0000001001100 0000001001101 0000001110010 0000001110011 0000001110100 0000001110101 "
    "0000001110110 0000001110111 0000001010010 0000001010011 0000001010100 0000001010101 0000001011010 0000001011011 "
    "0000001100100 0000001100101").split()
CCITT_EXT_MAKEUP = (
    "00000001000 00000001100 00000001101 000000010010 000000010011 000000010100 000000010101 000000010110 000000010111 "
    "000000011100 000000011101 000000011110 000000011111").split()
CCITT_EOL = "000000000001"
CCITT_VERTICAL = {-3: "0000010", -2: "000010", -1: "010", 0: "1", 1: "011", 2: "000011", 3: "0000011"}  # T.4 Table 4


def ccitt_run_codes(run: int, black: bool) -> str:
    """T.4 4.1.2 / T.6 2.2.4 Step 2 iii: make-up codes (2560 repeated for runs >= 2624) then one terminating code."""
    out = ""
    while run >= 2560:
        out += CCITT_EXT_MAKEUP[-1]
        run -= 2560
    if run >= 64:
        m = run // 64
        out += (CCITT_BLACK_MAKEUP if black else CCITT_WHITE_MAKEUP)[m - 1] if m <= 27 else CCITT_EXT_MAKEUP[m - 28]
        run %= 64
    return out + (CCITT_BLACK_TERM if black else CCITT_WHITE_TERM)[run]


def ccitt_encode_1d(row: list[bool]) -> str:
    """T.4 4.1: alternating runs from white (the first white run may be 0)."""
    out, pos, black = "", 0, False
    while pos < len(row):
        end = pos
        while end < len(row) and row[end] == black:
            end += 1
        out += ccitt_run_codes(end - pos, black)
        pos, black = end, not black
    return out


def ccitt_encode_2d(row: list[bool], ref: list[bool]) -> str:
    """T.4 4.2.1.3 Figure 7 / T.6 2.2: pass, vertical and horizontal modes against the reference line."""
    w = len(row)

    def px(line: list[bool], x: int) -> bool:
        return x >= 0 and line[x]

    def next_change(line: list[bool], after: int, colour: bool) -> int:
        p = after + 1
        while p < w and line[p] == colour:
            p += 1
        return min(p, w)

    out, a0, colour = "", -1, False
    while a0 < w:
        a1 = next_change(row, a0, colour)
        b1 = a0 + 1
        while b1 < w and not (px(ref, b1) != px(ref, b1 - 1) and px(ref, b1) != colour):
            b1 += 1
        b2 = b1 + 1
        while b2 < w and px(ref, b2) == px(ref, b1):
            b2 += 1
        b2 = min(b2, w)
        if b2 < a1:
            out += "0001"
            a0 = b2
        elif abs(a1 - b1) <= 3:
            out += CCITT_VERTICAL[a1 - b1]
            a0, colour = a1, not colour
        else:
            a2 = next_change(row, a1, not colour)
            out += "001" + ccitt_run_codes(a1 - max(a0, 0), colour) + ccitt_run_codes(a2 - a1, not colour)
            a0 = a2
    return out


def ccitt_encode(rows: list[list[bool]], k: int = 0, end_of_line: bool = False, byte_align: bool = False,
                 end_of_block: bool = True) -> bytes:
    """Frames coded lines as CCITTFaxDecode (Table 11) expects: EOL (+ tag bit for K > 0, T.4 4.2.2) before each line when
    EndOfLine or K > 0, fill so the EOL ends on a byte boundary (or pad before the line when there are no EOLs) under
    EncodedByteAlign, then EOFB (2 EOL, T.6 2.4.1.1) or RTC (6 EOL / 6 EOL+1, T.4 4.1.4, 4.2.4); zero pad to a byte."""
    bits: list[str] = []
    count = 0

    def put(s: str) -> None:
        nonlocal count
        bits.append(s)
        count += len(s)

    def pad_to(multiple_end: int = 0) -> None:
        while (count + multiple_end) % 8:
            put("0")

    width = len(rows[0]) if rows else 0
    prev = [False] * width
    for i, row in enumerate(rows):
        two_d = k < 0 or (k > 0 and i % k != 0)
        if end_of_line or k > 0:
            eol = CCITT_EOL + ("" if k <= 0 else ("0" if two_d else "1"))
            if byte_align:
                pad_to(len(eol))
            put(eol)
        elif byte_align:
            pad_to()
        put(ccitt_encode_2d(row, prev) if two_d else ccitt_encode_1d(row))
        prev = row
    if end_of_block:
        if byte_align:
            pad_to()
        put(CCITT_EOL * 2 if k < 0 else (CCITT_EOL + ("1" if k > 0 else "")) * 6)
    pad_to()
    s = "".join(bits)
    return bytes(int(s[i:i + 8], 2) for i in range(0, len(s), 8))


def ccitt_sample_bitmap(width: int, height: int, seed: int = 63) -> list[list[bool]]:
    """A deterministic bitmap (port of CcittEncoder.SampleBitmap): every 8 rows a white row, a black row, a dithered gradient, a
    row starting with a long black run, and four rows of drifting text-like strokes (vertical and pass modes)."""
    state = seed
    rows = []
    for y in range(height):
        kind = y % 8
        if kind == 0:
            row = [False] * width
        elif kind == 1:
            row = [True] * width
        elif kind == 2:
            row = []
            for x in range(width):
                state = (state * 1664525 + 1013904223) & 0xFFFFFFFF
                row.append((state >> 16) % width < x)
        elif kind == 3:
            row = [x < width * 2 // 3 or x % 97 == 5 for x in range(width)]
        else:
            row = []
            for x in range(width):
                phase = (x + y // 3 + seed) % 23
                row.append(phase < 3 or (phase in (9, 10) and y % 3 != 0) or ((x // 41) % 5 == y % 5 and phase < 15))
        rows.append(row)
    return rows


def ccitt_pack(rows: list[list[bool]], black_is_1: bool = False) -> bytes:
    """The expected CCITTFaxDecode output: ceil(w/8) bytes per row, MSB first, black 0 (1 under BlackIs1), pad bits white."""
    out = bytearray()
    for row in rows:
        bits = [(1 if b else 0) if black_is_1 else (0 if b else 1) for b in row]
        bits += [0 if black_is_1 else 1] * (-len(row) % 8)
        out += bytes(int("".join(map(str, bits[i:i + 8])), 2) for i in range(0, len(bits), 8))
    return bytes(out)


def ccitt_image(width: int, height: int, parms: bytes, data: bytes, extra: bytes = b"") -> bytes:
    """A page painting one DeviceGray 1-bit CCITTFaxDecode image of ``width`` x ``height`` with DecodeParms ``parms``."""
    return one_image(b"/Width %d /Height %d /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /CCITTFaxDecode "
                     b"/DecodeParms << %s >>%s" % (width, height, parms, extra), data)


def gen_ccitt_g3_1d() -> bytes:
    """7.4.6 Group 3 1-D (K 0): 203 x 40 (Columns not a multiple of 8), no EOLs, no RTC (EndOfBlock false, Rows 40)."""
    rows = ccitt_sample_bitmap(203, 40)
    return ccitt_image(203, 40, b"/K 0 /Columns 203 /Rows 40 /EndOfBlock false", ccitt_encode(rows, 0, end_of_block=False))


def gen_ccitt_g3_1d_eol_align() -> bytes:
    """7.4.6 Group 3 1-D with EndOfLine and EncodedByteAlign: fill before each EOL so it ends on a byte boundary, RTC, no Rows."""
    rows = ccitt_sample_bitmap(150, 30)
    return ccitt_image(150, 30, b"/K 0 /Columns 150 /EndOfLine true /EncodedByteAlign true",
                       ccitt_encode(rows, 0, end_of_line=True, byte_align=True))


def gen_ccitt_g3_2d() -> bytes:
    """7.4.6 Group 3 2-D (K 4): EOL + tag bit before every line, a 1-D line every 4th, 2600 columns (extended make-up codes,
    T.4 Table 3b), RTC of 6 x (EOL + 1)."""
    rows = ccitt_sample_bitmap(2600, 30)
    return ccitt_image(2600, 30, b"/K 4 /Columns 2600 /Rows 30 /EndOfLine true", ccitt_encode(rows, 4, end_of_line=True))


def gen_ccitt_g4() -> bytes:
    """7.4.6 Group 4 (K -1): 1728 x 40 (Columns given explicitly at its default), EOFB, no Rows."""
    rows = ccitt_sample_bitmap(1728, 40)
    return ccitt_image(1728, 40, b"/K -1 /Columns 1728", ccitt_encode(rows, -1))


def gen_ccitt_g4_no_eob() -> bytes:
    """7.4.6 Group 4 without EOFB: EndOfBlock false, Rows 40 ends the data."""
    rows = ccitt_sample_bitmap(120, 40)
    return ccitt_image(120, 40, b"/K -1 /Columns 120 /Rows 40 /EndOfBlock false", ccitt_encode(rows, -1, end_of_block=False))


def gen_ccitt_g4_align() -> bytes:
    """7.4.6 Group 4 with EncodedByteAlign: every line starts on a byte boundary (no EOLs), EOFB aligned too."""
    rows = ccitt_sample_bitmap(77, 24)
    return ccitt_image(77, 24, b"/K -1 /Columns 77 /EncodedByteAlign true", ccitt_encode(rows, -1, byte_align=True))


def gen_ccitt_blackis1_mask() -> bytes:
    """7.4.6 BlackIs1 and 8.9.6.2 stencil masks: /Im0 is a Group 4 /ImageMask with BlackIs1 true and /Decode [1 0] (black pixels
    are 1 and paint), painted red; /Im1 the same bitmap with BlackIs1 false and the default Decode [0 1] (black pixels are 0 and
    paint), painted blue below it."""
    rows = ccitt_sample_bitmap(48, 16)
    data = ccitt_encode(rows, -1)
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /Im0 5 0 R /Im1 6 0 R >> >>")),
        (4, stream(b"", b"1 0 0 rg q 192 0 0 64 72 600 cm /Im0 Do Q 0 0 1 rg q 192 0 0 64 72 520 cm /Im1 Do Q")),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 48 /Height 16 /ImageMask true /Decode [1 0] /Filter /CCITTFaxDecode "
                   b"/DecodeParms << /K -1 /Columns 48 /BlackIs1 true >>", data)),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 48 /Height 16 /ImageMask true /Filter /CCITTFaxDecode "
                   b"/DecodeParms << /K -1 /Columns 48 >>", data)),
    ], binary=True)


def gen_ccitt_inline() -> bytes:
    """8.9.7 inline image with the /CCF abbreviation: /F /CCF /DP << /K -1 /Columns 64 >> (DecodeParms keys are not
    abbreviated), a 64 x 16 image mask, EOFB, and /L."""
    data = ccitt_encode(ccitt_sample_bitmap(64, 16), -1)
    content = (b"q 128 0 0 32 72 600 cm BI /W 64 /H 16 /IM true /F /CCF /DP << /K -1 /Columns 64 >> /L %d ID " % len(data)
               + data + b" EI Q")
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4)),
        (4, stream(b"", content)),
    ], binary=True)


def gen_ccitt_g3_damaged() -> bytes:
    """Broken: Group 3 1-D with EOLs and DamagedRowsBeforeError 2 whose row 5 (of 24) holds an invalid code (13 bits that are
    neither a run code nor an EOL); a decoder resynchronizes at the next EOL and replaces the row by row 4."""
    rows = ccitt_sample_bitmap(96, 24)
    bits = "".join(CCITT_EOL + ("0000000000111" if y == 5 else ccitt_encode_1d(row)) for y, row in enumerate(rows))
    bits += CCITT_EOL * 6
    bits += "0" * (-len(bits) % 8)
    data = bytes(int(bits[i:i + 8], 2) for i in range(0, len(bits), 8))
    return ccitt_image(96, 24, b"/K 0 /Columns 96 /EndOfLine true /DamagedRowsBeforeError 2", data)


def gen_ccitt_g4_truncated() -> bytes:
    """Broken: a 64 x 32 Group 4 image whose data is cut in the middle of row 20 (the first 20 rows' bytes plus 3 more)."""
    rows = ccitt_sample_bitmap(64, 32)
    whole = ccitt_encode(rows, -1, end_of_block=False)
    head = len(ccitt_encode(rows[:20], -1, end_of_block=False))
    assert head + 3 < len(ccitt_encode(rows[:21], -1, end_of_block=False))
    return ccitt_image(64, 32, b"/K -1 /Columns 64", whole[:head + 3])


# ---------------------------------------------------------------------------
# DCTDecode (clause 7.4.8): a minimal baseline JPEG encoder (ITU-T T.81), integer arithmetic only so the bytes never depend on
# the platform's floating point
# ---------------------------------------------------------------------------

# T.81 Figure A.6: the natural (row-major) index of each zig-zag position.
JPEG_ZIGZAG = [
    0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
    35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55,
    62, 63,
]

# T.81 Tables K.1 and K.2 (natural order): the example luminance and chrominance quantization tables.
JPEG_LUMA_QUANT = [
    16, 11, 10, 16, 24, 40, 51, 61, 12, 12, 14, 19, 26, 58, 60, 55, 14, 13, 16, 24, 40, 57, 69, 56, 14, 17, 22, 29, 51, 87,
    80, 62, 18, 22, 37, 56, 68, 109, 103, 77, 24, 35, 55, 64, 81, 104, 113, 92, 49, 64, 78, 87, 103, 121, 120, 101, 72, 92,
    95, 98, 112, 100, 103, 99,
]
JPEG_CHROMA_QUANT = [
    17, 18, 24, 47, 99, 99, 99, 99, 18, 21, 26, 66, 99, 99, 99, 99, 24, 26, 56, 99, 99, 99, 99, 99, 47, 66, 99, 99, 99, 99,
    99, 99] + [99] * 32

# T.81 Tables K.3 to K.6: the typical Huffman tables as (BITS, HUFFVAL).
JPEG_DC_LUMA = ([0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0], list(range(12)))
JPEG_DC_CHROMA = ([0, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0], list(range(12)))
JPEG_AC_LUMA = ([0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 125], list(bytes.fromhex(
    "01020300041105122131410613516107227114328191a1082342b1c11552d1f02433627282090a161718191a25262728292a3435363738393a"
    "434445464748494a535455565758595a636465666768696a737475767778797a838485868788898a92939495969798999aa2a3a4a5a6a7a8a9"
    "aab2b3b4b5b6b7b8b9bac2c3c4c5c6c7c8c9cad2d3d4d5d6d7d8d9dae1e2e3e4e5e6e7e8e9eaf1f2f3f4f5f6f7f8f9fa")))
JPEG_AC_CHROMA = ([0, 2, 1, 2, 4, 4, 3, 4, 7, 5, 4, 4, 0, 1, 2, 119], list(bytes.fromhex(
    "000102031104052131061241510761711322328108144291a1b1c109233352f0156272d10a162434e125f11718191a262728292a3536373839"
    "3a434445464748494a535455565758595a636465666768696a737475767778797a82838485868788898a92939495969798999aa2a3a4a5a6a7"
    "a8a9aab2b3b4b5b6b7b8b9bac2c3c4c5c6c7c8c9cad2d3d4d5d6d7d8d9dae2e3e4e5e6e7e8e9eaf2f3f4f5f6f7f8f9fa")))

# cos((2x + 1) u pi / 16) scaled by 2^13, and C(u) (1/sqrt 2 for u = 0) scaled by 2^13 (T.81 A.3.3).
JPEG_COS = [[round(math.cos((2 * x + 1) * u * math.pi / 16) * 8192) for u in range(8)] for x in range(8)]
JPEG_CU = [round(8192 / math.sqrt(2))] + [8192] * 7


def jpeg_huffman_codes(table: tuple[list[int], list[int]]) -> dict[int, tuple[int, int]]:
    """T.81 Annex C (Figures C.1 to C.3): symbol -> (code, length)."""
    bits, values = table
    codes: dict[int, tuple[int, int]] = {}
    code = 0
    k = 0
    for length in range(1, 17):
        for _ in range(bits[length - 1]):
            codes[values[k]] = (code, length)
            code += 1
            k += 1
        code <<= 1
    return codes


def jpeg_round_div(numerator: int, denominator: int) -> int:
    """numerator / denominator rounded half away from zero (denominator > 0)."""
    q = (abs(numerator) * 2 + denominator) // (2 * denominator)
    return q if numerator >= 0 else -q


def jpeg_fdct_quantize(block: list[int], quant: list[int]) -> list[int]:
    """T.81 A.3.3 forward DCT of 64 level-shifted samples (natural order), then A.3.4 quantization; integer arithmetic."""
    rows = [[sum(block[8 * y + x] * JPEG_COS[x][u] for x in range(8)) for u in range(8)] for y in range(8)]
    out = []
    for v in range(8):
        for u in range(8):
            total = sum(rows[y][u] * JPEG_COS[y][v] for y in range(8)) * JPEG_CU[u] * JPEG_CU[v]
            coefficient = jpeg_round_div(total, 4 << 52)
            out.append(jpeg_round_div(coefficient, quant[8 * v + u]))
    return out


class JpegBitWriter:
    """T.81 B.1.1.5 entropy-coded segment: MSB first, a 00 stuffed after every FF, padding with 1 bits."""

    def __init__(self) -> None:
        self.out = bytearray()
        self.acc = 0
        self.n = 0

    def write(self, value: int, length: int) -> None:
        self.acc = (self.acc << length) | (value & ((1 << length) - 1))
        self.n += length
        while self.n >= 8:
            self.n -= 8
            byte = (self.acc >> self.n) & 0xFF
            self.out.append(byte)
            if byte == 0xFF:
                self.out.append(0)
        self.acc &= (1 << self.n) - 1

    def flush(self) -> None:
        if self.n:
            self.write((1 << (8 - self.n)) - 1, 8 - self.n)


def jpeg_category(value: int) -> int:
    return abs(value).bit_length()


def jpeg_encode_block(w: JpegBitWriter, coefficients: list[int], previous_dc: int, dc: dict, ac: dict) -> int:
    """T.81 F.1.2.1 and F.1.2.2 (Figures F.1 to F.5): the DC difference and the AC run/size codes of one block."""
    diff = coefficients[0] - previous_dc
    size = jpeg_category(diff)
    w.write(*dc[size])
    if size:
        w.write(diff if diff > 0 else diff - 1, size)
    run = 0
    for k in range(1, 64):
        value = coefficients[JPEG_ZIGZAG[k]]
        if value == 0:
            run += 1
            continue
        while run > 15:
            w.write(*ac[0xF0])
            run -= 16
        size = jpeg_category(value)
        w.write(*ac[(run << 4) | size])
        w.write(value if value > 0 else value - 1, size)
        run = 0
    if run:
        w.write(*ac[0x00])
    return coefficients[0]


def jpeg_segment(marker: int, body: bytes) -> bytes:
    return bytes([0xFF, marker]) + struct.pack(">H", len(body) + 2) + body


def jpeg_encode(width: int, height: int, planes: list[list[list[int]]], sampling: list[tuple[int, int]],
                restart_interval: int = 0, ids: bytes = b"\x01\x02\x03", jfif: bool = True,
                adobe_transform: int | None = None) -> bytes:
    """A baseline (SOF0) JPEG of 1 to 4 components, one interleaved scan, the K.1/K.2 quantization tables (component 0 uses the
    luminance tables, the others the chrominance ones) and the K.3-K.6 Huffman tables. ``planes`` are full-resolution sample
    planes (planes[c][y][x], 0-255, already in the coded colour space); a subsampled component is the mean of each Hmax/H x
    Vmax/V box of its plane (A.1.1), padded by edge replication to whole MCUs (A.2.4)."""
    count = len(planes)
    hmax = max(h for h, _ in sampling)
    vmax = max(v for _, v in sampling)
    if count == 1:
        sampling = [(1, 1)]
        hmax = vmax = 1
    mcus_x = -(-width // (8 * hmax))
    mcus_y = -(-height // (8 * vmax))
    components = []
    for c, (h, v) in enumerate(sampling):
        sx, sy = hmax // h, vmax // v
        cw, ch = -(-width * h // hmax), -(-height * v // vmax)
        plane = planes[c]
        samples = [[0] * cw for _ in range(ch)]
        for y in range(ch):
            for x in range(cw):
                box = [plane[min(height - 1, y * sy + j)][min(width - 1, x * sx + i)] for j in range(sy) for i in range(sx)]
                samples[y][x] = (sum(box) + len(box) // 2) // len(box)
        components.append((h, v, cw, ch, samples))

    quant = [JPEG_LUMA_QUANT, JPEG_CHROMA_QUANT]
    dc = [jpeg_huffman_codes(JPEG_DC_LUMA), jpeg_huffman_codes(JPEG_DC_CHROMA)]
    ac = [jpeg_huffman_codes(JPEG_AC_LUMA), jpeg_huffman_codes(JPEG_AC_CHROMA)]
    w = JpegBitWriter()
    predictors = [0] * count
    mcu = 0
    restarts = 0
    for my in range(mcus_y):
        for mx in range(mcus_x):
            if restart_interval and mcu and mcu % restart_interval == 0:
                w.flush()
                w.out += bytes([0xFF, 0xD0 + restarts % 8])
                restarts += 1
                predictors = [0] * count
            for c, (h, v, cw, ch, samples) in enumerate(components):
                t = min(c, 1)
                for by in range(v):
                    for bx in range(h):
                        x0, y0 = (mx * h + bx) * 8, (my * v + by) * 8
                        block = [samples[min(ch - 1, y0 + j)][min(cw - 1, x0 + i)] - 128 for j in range(8) for i in range(8)]
                        predictors[c] = jpeg_encode_block(w, jpeg_fdct_quantize(block, quant[t]), predictors[c], dc[t], ac[t])
            mcu += 1
    w.flush()

    out = bytearray(b"\xff\xd8")
    if jfif:
        out += jpeg_segment(0xE0, b"JFIF\x00\x01\x01\x00\x00\x01\x00\x01\x00\x00")
    if adobe_transform is not None:
        out += jpeg_segment(0xEE, b"Adobe" + struct.pack(">HHHB", 100, 0, 0, adobe_transform))
    tables = 1 if count == 1 else 2
    out += jpeg_segment(0xDB, b"".join(bytes([t]) + bytes(quant[t][JPEG_ZIGZAG[k]] for k in range(64)) for t in range(tables)))
    out += jpeg_segment(0xC0, struct.pack(">BHHB", 8, height, width, count) + b"".join(
        bytes([ids[c], (h << 4) | v, min(c, 1)]) for c, (h, v, _, _, _) in enumerate(components)))
    huffman = [(0x00, JPEG_DC_LUMA), (0x10, JPEG_AC_LUMA), (0x01, JPEG_DC_CHROMA), (0x11, JPEG_AC_CHROMA)][:2 * tables]
    out += jpeg_segment(0xC4, b"".join(bytes([tc]) + bytes(bits) + bytes(values) for tc, (bits, values) in huffman))
    if restart_interval:
        out += jpeg_segment(0xDD, struct.pack(">H", restart_interval))
    out += jpeg_segment(0xDA, bytes([count]) + b"".join(bytes([ids[c], 0x11 * min(c, 1)]) for c in range(count)) + b"\x00\x3f\x00")
    out += w.out + b"\xff\xd9"
    return bytes(out)


def rgb_to_ycbcr(r: int, g: int, b: int) -> tuple[int, int, int]:
    """The JFIF / CCIR 601-1 RGB to YCbCr transform (Adobe TN 5116 13.1) in 16-bit fixed point, clamped."""
    y = (19595 * r + 38470 * g + 7471 * b + 32768) >> 16
    cb = (-11059 * r - 21709 * g + 32768 * b + (128 << 16) + 32767) >> 16
    cr = (32768 * r - 27439 * g - 5329 * b + (128 << 16) + 32767) >> 16
    return y, max(0, min(255, cb)), max(0, min(255, cr))


def dct_test_picture(width: int, height: int) -> list[list[tuple[int, int, int]]]:
    """A smooth RGB picture with sharp features: a diagonal ramp, a dark disc and a white bar, so every coefficient band is used."""
    picture = []
    for y in range(height):
        row = []
        for x in range(width):
            r, g, b = (255 * x) // (width - 1), (255 * y) // (height - 1), 255 - (127 * (x + y)) // (width + height - 2)
            if (2 * x - width) ** 2 + (2 * y - height) ** 2 <= (height * 3 // 5) ** 2:
                r, g, b = r // 4, g // 4, 64
            if height // 3 <= y < height // 3 + 3:
                r = g = b = 255
            row.append((r, g, b))
        picture.append(row)
    return picture


def dct_color_jpeg() -> bytes:
    """45 x 29 YCbCr 4:2:0 (partial MCUs on both axes), JFIF, restart interval of 2 MCUs."""
    picture = dct_test_picture(45, 29)
    ycc = [[rgb_to_ycbcr(*pixel) for pixel in row] for row in picture]
    planes = [[[pixel[c] for pixel in row] for row in ycc] for c in range(3)]
    return jpeg_encode(45, 29, planes, [(2, 2), (1, 1), (1, 1)], restart_interval=2)


def dct_gray_jpeg() -> bytes:
    """37 x 21 grayscale, one component, no JFIF segment."""
    picture = dct_test_picture(37, 21)
    plane = [[(r * 77 + g * 150 + b * 29 + 128) >> 8 for r, g, b in row] for row in picture]
    return jpeg_encode(37, 21, [plane], [(1, 1)], jfif=False)


def jpeg_component_blocks(width: int, height: int, planes: list[list[list[int]]], sampling: list[tuple[int, int]]):
    """Per component (h, v, blocks wide, blocks high, quantized blocks over the extent padded to whole MCUs), as ``jpeg_encode``
    computes them (box-averaged subsampling, edge replication, K.1/K.2 tables: component 0 luminance, the others chrominance)."""
    hmax = max(h for h, _ in sampling)
    vmax = max(v for _, v in sampling)
    mcus_x = -(-width // (8 * hmax))
    mcus_y = -(-height // (8 * vmax))
    out = []
    for c, (h, v) in enumerate(sampling):
        sx, sy = hmax // h, vmax // v
        cw, ch = -(-width * h // hmax), -(-height * v // vmax)
        plane = planes[c]
        samples = [[0] * cw for _ in range(ch)]
        for y in range(ch):
            for x in range(cw):
                box = [plane[min(height - 1, y * sy + j)][min(width - 1, x * sx + i)] for j in range(sy) for i in range(sx)]
                samples[y][x] = (sum(box) + len(box) // 2) // len(box)
        quant = JPEG_LUMA_QUANT if c == 0 else JPEG_CHROMA_QUANT
        blocks = [[jpeg_fdct_quantize([samples[min(ch - 1, by * 8 + j)][min(cw - 1, bx * 8 + i)] - 128
                                       for j in range(8) for i in range(8)], quant)
                   for bx in range(mcus_x * h)] for by in range(mcus_y * v)]
        out.append((h, v, -(-cw // 8), -(-ch // 8), blocks))
    return mcus_x, mcus_y, out


def jpeg_encode_progressive(width: int, height: int, planes: list[list[list[int]]], sampling: list[tuple[int, int]]) -> bytes:
    """A progressive (SOF2) JPEG of three components, Huffman-coded with the Annex K tables (T.81 Annex G): an interleaved DC
    first scan with successive approximation (Al = 1, G.1.2.1), one AC first scan per component and band (1-5, then 6-63, Al = 0,
    each band ending with EOB0, so EOBRUN is always 1; G.1.2.2), and the interleaved DC refinement scan (Ah = 1, Al = 0: one raw
    bit per block)."""
    mcus_x, mcus_y, components = jpeg_component_blocks(width, height, planes, sampling)
    dc = [jpeg_huffman_codes(JPEG_DC_LUMA), jpeg_huffman_codes(JPEG_DC_CHROMA)]
    ac = [jpeg_huffman_codes(JPEG_AC_LUMA), jpeg_huffman_codes(JPEG_AC_CHROMA)]
    ids = b"\x01\x02\x03"
    scans = bytearray()

    def interleaved(visit) -> None:
        for my in range(mcus_y):
            for mx in range(mcus_x):
                for c, (h, v, _, _, blocks) in enumerate(components):
                    for by in range(v):
                        for bx in range(h):
                            visit(c, blocks[my * v + by][mx * h + bx])

    def scan(selector: bytes, ss: int, se: int, ah: int, al: int, data: bytes) -> None:
        scans.extend(jpeg_segment(0xDA, bytes([len(selector) // 2]) + selector + bytes([ss, se, (ah << 4) | al])) + data)

    # DC first: the differences of the DC coefficients shifted right by Al (an arithmetic shift, A.4).
    w = JpegBitWriter()
    predictors = [0, 0, 0]

    def dc_first(c: int, block: list[int]) -> None:
        value = block[0] >> 1
        diff = value - predictors[c]
        predictors[c] = value
        size = jpeg_category(diff)
        w.write(*dc[min(c, 1)][size])
        if size:
            w.write(diff if diff > 0 else diff - 1, size)

    interleaved(dc_first)
    w.flush()
    scan(b"\x01\x00\x02\x11\x03\x11", 0, 0, 0, 1, bytes(w.out))

    for c, (_, _, wide, high, blocks) in enumerate(components):
        for ss, se in ((1, 5), (6, 63)):
            w = JpegBitWriter()
            table = ac[min(c, 1)]
            for by in range(high):
                for bx in range(wide):
                    block = blocks[by][bx]
                    run = 0
                    for k in range(ss, se + 1):
                        value = block[JPEG_ZIGZAG[k]]
                        if value == 0:
                            run += 1
                            continue
                        while run > 15:
                            w.write(*table[0xF0])
                            run -= 16
                        size = jpeg_category(value)
                        w.write(*table[(run << 4) | size])
                        w.write(value if value > 0 else value - 1, size)
                        run = 0
                    if run:
                        w.write(*table[0x00])
            w.flush()
            scan(bytes([ids[c], min(c, 1)]), ss, se, 0, 0, bytes(w.out))

    # DC refinement: bit 0 of each DC coefficient, no Huffman coding (G.1.2.1).
    w = JpegBitWriter()
    interleaved(lambda c, block: w.write(block[0] & 1, 1))
    w.flush()
    scan(b"\x01\x00\x02\x00\x03\x00", 0, 0, 1, 0, bytes(w.out))

    out = bytearray(b"\xff\xd8")
    out += jpeg_segment(0xE0, b"JFIF\x00\x01\x01\x00\x00\x01\x00\x01\x00\x00")
    out += jpeg_segment(0xDB, b"".join(bytes([t]) + bytes(q[JPEG_ZIGZAG[k]] for k in range(64))
                                       for t, q in enumerate((JPEG_LUMA_QUANT, JPEG_CHROMA_QUANT))))
    out += jpeg_segment(0xC2, struct.pack(">BHHB", 8, height, width, 3) + b"".join(
        bytes([ids[c], (h << 4) | v, min(c, 1)]) for c, (h, v) in enumerate(sampling)))
    huffman = [(0x00, JPEG_DC_LUMA), (0x10, JPEG_AC_LUMA), (0x01, JPEG_DC_CHROMA), (0x11, JPEG_AC_CHROMA)]
    out += jpeg_segment(0xC4, b"".join(bytes([tc]) + bytes(bits) + bytes(values) for tc, (bits, values) in huffman))
    out += scans + b"\xff\xd9"
    return bytes(out)


def dct_progressive_jpeg() -> bytes:
    """51 x 35 YCbCr 4:2:0 progressive (partial MCUs on both axes)."""
    picture = dct_test_picture(51, 35)
    ycc = [[rgb_to_ycbcr(*pixel) for pixel in row] for row in picture]
    planes = [[[pixel[c] for pixel in row] for row in ycc] for c in range(3)]
    return jpeg_encode_progressive(51, 35, planes, [(2, 2), (1, 1), (1, 1)])


def dct_cmyk_picture(width: int, height: int) -> list[list[tuple[int, int, int, int]]]:
    """CMYK from the test picture: C, M, Y = 255 - R, G, B less a black ramp K growing to the right."""
    picture = []
    for y, row in enumerate(dct_test_picture(width, height)):
        cmyk = []
        for x, (r, g, b) in enumerate(row):
            k = (x * 160) // (width - 1)
            cmyk.append((max(0, 255 - r - k), max(0, 255 - g - k), max(0, 255 - b - k), k))
        picture.append(cmyk)
    return picture


def dct_cmyk_jpeg() -> bytes:
    """41 x 27 CMYK, Adobe APP14 transform 0 (no colour transform), 4:4:4, no JFIF."""
    picture = dct_cmyk_picture(41, 27)
    planes = [[[pixel[c] for pixel in row] for row in picture] for c in range(4)]
    return jpeg_encode(41, 27, planes, [(1, 1)] * 4, ids=b"CMYK", jfif=False, adobe_transform=0)


def dct_ycck_jpeg() -> bytes:
    """41 x 27 YCCK, Adobe APP14 transform 2, the inverted CMYK convention of Adobe's writers (stored value = 255 - ink), C and K
    sampled 2x2 and M, Y 1x1 as in pdf.js's cmykjpeg.pdf; YCCK = YCbCr of (255 - C, 255 - M, 255 - Y) and K (Adobe TN 5116
    §13.1)."""
    picture = dct_cmyk_picture(41, 27)
    ycck = []
    for row in picture:
        out = []
        for c, m, y, k in row:
            stored = (255 - c, 255 - m, 255 - y, 255 - k)
            out.append(rgb_to_ycbcr(255 - stored[0], 255 - stored[1], 255 - stored[2]) + (stored[3],))
        ycck.append(out)
    planes = [[[pixel[c] for pixel in row] for row in ycck] for c in range(4)]
    return jpeg_encode(41, 27, planes, [(2, 2), (1, 1), (1, 1), (2, 2)], ids=b"\x01\x02\x03\x04", jfif=False, adobe_transform=2)


def gen_dct_progressive() -> bytes:
    """7.4.8 DCTDecode: a progressive (ITU-T T.81 Annex G) JPEG image XObject, 51 x 35 DeviceRGB, YCbCr 4:2:0, with DC
    successive approximation and AC spectral selection, written by ``jpeg_encode_progressive``. PDF 1.3 is the first version
    with progressive JPEG (7.4.8)."""
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /Im0 5 0 R >> >>")),
        (4, stream(b"", b"q 204 0 0 140 72 600 cm /Im0 Do Q")),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 51 /Height 35 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
                   b"/Filter /DCTDecode", dct_progressive_jpeg())),
    ], binary=True)


def gen_dct_cmyk() -> bytes:
    """7.4.8 DCTDecode with four components, 8.9.5.2 Decode: `/Im0` a 41 x 27 CMYK JPEG (APP14 transform 0) in DeviceCMYK;
    `/Im1` the same picture as an Adobe-inverted YCCK JPEG (APP14 transform 2), whose `/Decode [1 0 1 0 1 0 1 0]` undoes the
    inversion (Table 13: the APP14 code selects YCCK; the inversion is the Decode array's, never the codec's)."""
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /Im0 5 0 R /Im1 6 0 R >> >>")),
        (4, stream(b"", b"q 164 0 0 108 72 600 cm /Im0 Do Q q 164 0 0 108 300 600 cm /Im1 Do Q")),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 41 /Height 27 /ColorSpace /DeviceCMYK /BitsPerComponent 8 "
                   b"/Filter /DCTDecode", dct_cmyk_jpeg())),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 41 /Height 27 /ColorSpace /DeviceCMYK /BitsPerComponent 8 "
                   b"/Decode [1 0 1 0 1 0 1 0] /Filter /DCTDecode", dct_ycck_jpeg())),
    ], binary=True)


def gen_dct_baseline() -> bytes:
    """7.4.8 DCTDecode: two baseline JPEG image XObjects painted side by side, a 45 x 29 YCbCr 4:2:0 DeviceRGB image with a
    restart interval (Im0) and a 37 x 21 DeviceGray image (Im1), both encoded by ``jpeg_encode``."""
    color = dct_color_jpeg()
    gray = dct_gray_jpeg()
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /Im0 5 0 R /Im1 6 0 R >> >>")),
        (4, stream(b"", b"q 180 0 0 116 72 600 cm /Im0 Do Q q 148 0 0 84 300 600 cm /Im1 Do Q")),
        (5, stream(b"/Type /XObject /Subtype /Image /Width 45 /Height 29 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
                   b"/Filter /DCTDecode", color)),
        (6, stream(b"/Type /XObject /Subtype /Image /Width 37 /Height 21 /ColorSpace /DeviceGray /BitsPerComponent 8 "
                   b"/Filter /DCTDecode", gray)),
    ], binary=True)


# T.88 Figures 3 to 6 in reading order: (dx, dy) of a fixed pixel, or ("A", n) for AT pixel n at its nominal slot.
JBIG2_TEMPLATES = [
    [("A", 4), (-1, -2), (0, -2), (1, -2), ("A", 3), ("A", 2), (-2, -1), (-1, -1), (0, -1), (1, -1), (2, -1), ("A", 1),
     (-4, 0), (-3, 0), (-2, 0), (-1, 0)],
    [(-1, -2), (0, -2), (1, -2), (2, -2), (-2, -1), (-1, -1), (0, -1), (1, -1), (2, -1), ("A", 1), (-3, 0), (-2, 0), (-1, 0)],
    [(-1, -2), (0, -2), (1, -2), (-2, -1), (-1, -1), (0, -1), (1, -1), ("A", 1), (-2, 0), (-1, 0)],
    [(-3, -1), (-2, -1), (-1, -1), (0, -1), (1, -1), ("A", 1), (-4, 0), (-3, 0), (-2, 0), (-1, 0)],
]
JBIG2_NOMINAL_AT = [[(3, -1), (-3, -1), (2, -2), (-2, -2)], [(3, -1)], [(2, -1)], [(2, -1)]]
JBIG2_SLTP = [0x9B25, 0x0795, 0x00E5, 0x0195]  # Figures 8 to 11 gathered in the same order


def jbig2_encode_generic(rows: list[list[bool]], template: int, tpgdon: bool, at: list[tuple[int, int]] | None = None) -> bytes:
    """T.88 6.2.5: template-based arithmetic coding of a bitmap (True = 1 = black) with typical prediction, through the MQ
    coder of E.2 (shared with JPEG 2000), terminated by FLUSH and the 0xFF 0xAC marker. AT pixels keep their nominal bit."""
    at = at or JBIG2_NOMINAL_AT[template]
    height, width = len(rows), len(rows[0]) if rows else 0
    mq, cx, ltp = MqEncoder(), [0] * 65536, False

    def px(x: int, y: int) -> int:
        return 1 if 0 <= y < height and 0 <= x < width and rows[y][x] else 0

    for y in range(height):
        if tpgdon:
            typical = rows[y] == (rows[y - 1] if y else [False] * width)
            mq.encode(cx, JBIG2_SLTP[template], int(typical != ltp))
            ltp = typical
            if ltp:
                continue
        for x in range(width):
            context = 0
            for a, b in JBIG2_TEMPLATES[template]:
                dx, dy = at[b - 1] if a == "A" else (a, b)
                context = (context << 1) | px(x + dx, y + dy)
            mq.encode(cx, context, int(rows[y][x]))
    return mq.flush() + b"\xff\xac"


def jbig2_segment(number: int, seg_type: int, page: int, data: bytes) -> bytes:
    """T.88 7.2: a segment header (short page association, no referred-to segments) followed by its data part (D.1)."""
    return struct.pack(">IBBBI", number, seg_type, 0, page, len(data)) + data


def jbig2_page_info(width: int, height: int, flags: int = 0) -> bytes:
    """T.88 7.4.8: width, height, unknown resolution, page flags, no striping."""
    return struct.pack(">IIIIBH", width, height, 0, 0, flags, 0)


def jbig2_generic_region(rows: list[list[bool]], mmr: bool, template: int = 0, tpgdon: bool = False) -> bytes:
    """T.88 7.4.6: region information at (0, 0) with OR, generic region flags, nominal AT bytes, the coded bitmap."""
    header = struct.pack(">IIIIB", len(rows[0]), len(rows), 0, 0, 0) + bytes([int(mmr) | (template << 1) | (int(tpgdon) << 3)])
    if mmr:
        return header + ccitt_encode(rows, -1)
    at = b"".join(struct.pack(">bb", x, y) for x, y in JBIG2_NOMINAL_AT[template])
    return header + at + jbig2_encode_generic(rows, template, tpgdon)


def jbig2_comment(name: bytes, value: bytes) -> bytes:
    """T.88 7.4.15.1: a single-byte coded comment extension."""
    return struct.pack(">I", 0x20000000) + name + b"\0" + value + b"\0\0"


def gen_jbig2_generic() -> bytes:
    """7.4.7 JBIG2Decode with Table 12's JBIG2Globals: a 150 x 48 page (the CCITT sample bitmap, 1 = black) coded as one immediate
    lossless generic region, template 0 with typical prediction (T.88 6.2.5, 7.4.6); the globals stream holds one comment
    extension segment (page 0, 7.4.15.1). Embedded sequential organisation, page association 1, no file header, no EOP."""
    rows = ccitt_sample_bitmap(150, 48)
    page = (jbig2_segment(1, 48, 1, jbig2_page_info(150, 48))
            + jbig2_segment(2, 39, 1, jbig2_generic_region(rows, mmr=False, template=0, tpgdon=True)))
    globals_ = jbig2_segment(0, 62, 0, jbig2_comment(b"Title", b"Broadside JBIG2 globals"))
    return image_page([
        (5, stream(b"/Type /XObject /Subtype /Image /Width 150 /Height 48 /ColorSpace /DeviceGray /BitsPerComponent 1"
                   b" /Filter /JBIG2Decode /DecodeParms << /JBIG2Globals 6 0 R >>", page)),
        (6, stream(b"", globals_)),
    ], version="1.4")


def gen_jbig2_generic_mmr() -> bytes:
    """7.4.7 JBIG2Decode as an image mask (8.9.6.2): the same 150 x 48 bitmap as one MMR generic region (T.88 6.2.6, T.6 with
    EOFB); the filter's 0 = black samples paint with the default Decode [0 1]. No JBIG2Globals."""
    rows = ccitt_sample_bitmap(150, 48)
    page = jbig2_segment(0, 48, 1, jbig2_page_info(150, 48)) + jbig2_segment(1, 39, 1, jbig2_generic_region(rows, mmr=True))
    return one_image(b"/Width 150 /Height 48 /ImageMask true /Filter /JBIG2Decode", page, version="1.4")


# ITU-T T.88 Annex H.1, cut into embedded streams: segments 0 and 16 (the global symbol dictionaries), then each page's segments
# without its end-of-page segment, page associations rewritten to 1 (ISO 32000-2 7.4.7). The same bytes as Jbig2Samples.cs.
JBIG2_ANNEX_H_GLOBALS = bytes.fromhex(
    "000000000001000000001800010000000100000001e9cbf40026af04bff0782fe000400000001000010000000016080002ff00000001000000014fe78d681b142f3fffac")
JBIG2_ANNEX_H_PAGES = [
    bytes.fromhex(
        "000000013000010000001300000040000000380000000000000000010000000000020001010000001c00010000000200000002e5cdf80079e0841081f0821086"
        "1079f000800000000307420002010000003100000025000000080000000400000001000c0900100000000501100000000000000000000000000000000c400708"
        "7041d0000000042700010000002c000000360000002c000000040000000b000126a071cea7fffffffffffffffffffffffffffffffffffffff8f0000000051001"
        "010000002d0104040000000f20d184611845f2f97c8f11c39e45f2f97d42850aaa84622feeec446222352a0a83b9dcee7780000000061720050100000057000000"
        "2000000024000000100000000f00010000000800000009000000000000000004000000aaaaaaaa8008008036d5556b5ad40040042ee952d2d2d28aa54a002002"
        "23e09524b4928a4a925492d24a292a4940040040"),
    bytes.fromhex(
        "000000083000010000001300000040000000380000000000000000010000000000090001010000001b080002ff00000002000000024fe78c200e1dc7cf0111c4"
        "b26fffac0000000a07400009010000001f00000025000000080000000400000001000c08000000058d6e5a124085ffac0000000b270001000000230000003600"
        "00002c000000040000000b000803fffdff02fefefe04eeed87fbcb2bffac0000000c1001010000001c0604040000000f90716b6d99a7aa497df2e5481fdc68bc"
        "6e40bbffac0000000d17200c010000003e0000002000000024000000100000000f0002000000080000000900000000000000000400000087cb821e66a414eb3c"
        "4a15faccd6f3b16f4cedbfa7bfffac"),
    bytes.fromhex(
        "0000000f3000010000001300000025000000080000000000000000010000000000110021100100000020080202ffffffffff00000003000000024fe9d7d590c3"
        "b526a7fb6d14983fffac00000012072011010000002500000025000000080000000000000000008c1200000004a95c8bf4c37d966a28e5768fffac"),
]


def gen_jbig2_annex_h() -> bytes:
    """7.4.7 JBIG2Decode with symbol dictionaries, text regions, pattern dictionaries, halftone regions and refinement: the three
    pages of ITU-T T.88 Annex H.1 as three image XObjects sharing one JBIG2Globals stream (object 8, the two global symbol
    dictionaries). /Im0 is page 1 (64 x 56, Huffman and MMR coded), /Im1 page 2 (the same page arithmetically coded), /Im2 page 3
    (37 x 8, a refinement/aggregate dictionary and a refined text instance)."""
    images = b"".join(b"/Im%d %d 0 R " % (i, 5 + i) for i in range(3))
    content = b"q 64 0 0 56 72 600 cm /Im0 Do Q q 64 0 0 56 172 600 cm /Im1 Do Q q 37 0 0 8 272 600 cm /Im2 Do Q"
    sizes = [(64, 56), (64, 56), (37, 8)]
    objects = [
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << " + images + b">> >>")),
        (4, stream(b"", content)),
    ]
    for i, (data, (w, h)) in enumerate(zip(JBIG2_ANNEX_H_PAGES, sizes)):
        objects.append((5 + i, stream(b"/Type /XObject /Subtype /Image /Width %d /Height %d /ColorSpace /DeviceGray /BitsPerComponent 1"
                                      b" /Filter /JBIG2Decode /DecodeParms << /JBIG2Globals 8 0 R >>" % (w, h), data)))
    objects.append((8, stream(b"", JBIG2_ANNEX_H_GLOBALS)))
    return simple_file(objects, version="1.4", binary=True)



def _num(v: float) -> bytes:
    """A coordinate written with at most three decimals and no trailing zeros (7.3.3 real numbers)."""
    text = ("%.3f" % v).rstrip("0").rstrip(".")
    return (text if text not in ("-0", "") else "0").encode()


def _star(cx: float, cy: float, r: float) -> bytes:
    """A five-pointed star drawn as one self-intersecting pentagram (every second vertex), open (implicitly closed by the fill)."""
    pts = [(cx + r * math.cos(math.radians(90 + k * 144)), cy + r * math.sin(math.radians(90 + k * 144))) for k in range(5)]
    out = b"%s %s m" % (_num(pts[0][0]), _num(pts[0][1]))
    for x, y in pts[1:]:
        out += b" %s %s l" % (_num(x), _num(y))
    return out


def _circle(cx: float, cy: float, r: float, clockwise: bool) -> bytes:
    """A circle as four cubic Bezier curves (8.5.2.2 c) with the usual kappa 0.5523, closed with h."""
    k = 0.5523 * r
    if not clockwise:
        segs = [((cx + r, cy + k), (cx + k, cy + r), (cx, cy + r)), ((cx - k, cy + r), (cx - r, cy + k), (cx - r, cy)),
                ((cx - r, cy - k), (cx - k, cy - r), (cx, cy - r)), ((cx + k, cy - r), (cx + r, cy - k), (cx + r, cy))]
    else:
        segs = [((cx + r, cy - k), (cx + k, cy - r), (cx, cy - r)), ((cx - k, cy - r), (cx - r, cy - k), (cx - r, cy)),
                ((cx - r, cy + k), (cx - k, cy + r), (cx, cy + r)), ((cx + k, cy + r), (cx + r, cy + k), (cx + r, cy))]
    out = b"%s %s m" % (_num(cx + r), _num(cy))
    for a, b_, c in segs:
        out += b" %s %s %s %s %s %s c" % (_num(a[0]), _num(a[1]), _num(b_[0]), _num(b_[1]), _num(c[0]), _num(c[1]))
    return out + b" h"


def _square(x0: float, y0: float, x1: float, y1: float, clockwise: bool) -> bytes:
    """A closed axis-aligned square as m, l, l, l, h, counterclockwise (in PDF's y-up space) unless ``clockwise``."""
    corners = [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
    if clockwise:
        corners = [corners[0]] + corners[:0:-1]
    out = b"%s %s m" % (_num(corners[0][0]), _num(corners[0][1]))
    for x, y in corners[1:]:
        out += b" %s %s l" % (_num(x), _num(y))
    return out + b" h"


def gen_paths_fill_rules() -> bytes:
    """8.5.2 path construction (m, l, c, v, y, h), 8.5.3.3 filling: the non-zero winding number rule (f) and the even-odd rule (f*),
    implicit closing of open subpaths and a disregarded trailing moveto (8.5.3.3.1); 8.3.4 cm. One 400 x 300 page, white
    background. Top row: (A) a pentagram filled with f in DeviceRGB red, centre (65, 225), radius 55: the centre pentagon is inside
    (winding 2); (B) the same pentagram with f* in DeviceRGB blue at (195, 225): the centre pentagon is outside (even crossing count);
    (C) a circle of four c curves, radius 55, counterclockwise, with a clockwise circle of radius 25 inside, filled with f in DeviceCMYK
    0 0.5 1 0 at (325, 225): the inner circle has winding 0, so it is a hole. Bottom row: (D) two counterclockwise squares, 15..115
    and 40..90 by 20..120 and 45..95, filled with f in DeviceRGB 0 0.6 0: solid (winding 2 inside both); (E) the same two squares
    shifted to x 145..245 filled with f* in DeviceGray 0.3: a ring; (F) under q 0.866 0.5 -0.5 0.866 330 75 cm (a 30 degree
    rotation about (330, 75)), an open triangle (-50 -45, 10 -45, -20 45, no h) and a lens of a v curve and a y curve (25 -40 m
    55 0 25 40 v -5 0 25 -40 y h), then a trailing 0 0 m, filled with f in DeviceRGB 0.5 0 0.5, then Q."""
    content = b"\n".join([
        b"1 0 0 rg " + _star(65, 225, 55) + b" f",
        b"0 0 1 rg " + _star(195, 225, 55) + b" f*",
        b"0 0.5 1 0 k " + _circle(325, 225, 55, clockwise=False) + b" " + _circle(325, 225, 25, clockwise=True) + b" f",
        b"0 0.6 0 rg " + _square(15, 20, 115, 120, False) + b" " + _square(40, 45, 90, 95, False) + b" f",
        b"0.3 g " + _square(145, 20, 245, 120, False) + b" " + _square(170, 45, 220, 95, False) + b" f*",
        b"q 0.866 0.5 -0.5 0.866 330 75 cm 0.5 0 0.5 rg -50 -45 m 10 -45 l -20 45 l"
        b" 25 -40 m 55 0 25 40 v -5 0 25 -40 y h 0 0 m f Q",
    ]) + b"\n"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(mediabox=b"[0 0 400 300]", contents=4)),
        (4, stream(b"", content)),
    ])


def gen_page_rotation() -> bytes:
    """7.7.3.3 Table 31 Rotate and UserUnit, 14.11.2 CropBox. Four pages with MediaBox [0 0 200 100], each painting a red square at
    the user-space origin (0 0 40 40 re) and a green square in the opposite corner (160 60 40 40 re) on a white page: page 1
    /Rotate 90, page 2 /Rotate 180, page 3 /Rotate 270 (shown turned clockwise by that many degrees), page 4 /UserUnit 2 (PDF 1.6)
    with /CropBox [20 10 180 90], so it shows 160 x 80 units of 2/72 inch: 320 x 160 pixels at 72 DPI with both squares cut by
    the crop box. All four pages share one content stream (object 7)."""
    content = b"1 0 0 rg 0 0 40 40 re f 0 1 0 rg 160 60 40 40 re f\n"
    extras = [b" /Rotate 90", b" /Rotate 180", b" /Rotate 270", b" /UserUnit 2 /CropBox [20 10 180 90]"]
    objects = [(1, catalog()), (2, pages([3, 4, 5, 6]))]
    for i, extra in enumerate(extras):
        objects.append((3 + i, page(mediabox=b"[0 0 200 100]", contents=7, extra=extra)))
    objects.append((7, stream(b"", content)))
    return simple_file(objects)


def gen_paths_strokes() -> bytes:
    """8.5.3.2 stroking with the line parameters of 8.4.3 (width, cap, join, miter limit, dash pattern) and 10.7.5 automatic
    stroke adjustment. One 400 x 400 page, white background, four bands from the top. (A) y 300..400: three chevrons 14 wide, each
    with cap and join of the same number: 0 J 0 j (butt, miter) in DeviceRGB red, 1 J 1 j (round, round) green, 2 J 2 j (projecting
    square, bevel) blue. (B) y 200..300: two chevrons 8 wide, arms 60 long, that meet at 30 degrees (miter ratio 1 / sin 15 = 3.86): 4 M keeps
    the miter, 3.5 M bevels it (DeviceGray 0); a closed triangle (h) 6 wide whose three corners are mitered, in DeviceRGB 0.5 0 0.5.
    (C) y 100..200: lines 6 wide from x 20 to 200 dashed [12 6] 0, [12 6] 9 and [6 3 9] -3 (a negative phase, normalized by twice
    the array sum); [0 12] 0 with round caps (dots) and [0 12] 6 with projecting square caps along a slanted line (squares turned with
    it); right half, a rectangle (re) 6 wide dashed [30 10] 5, whose last dash runs on into the first across its start (a mitered
    corner), and a dashed curve, in DeviceRGB 0 0 0.8. (D) y 0..100: 0 w lines (the thinnest line: one device pixel) horizontal at
    y 90.3, vertical at x 30.6, diagonal, and a circle; 1 w rules at y 70 and x 100.5 without and, through /GS0 gs (SA true), with
    stroke adjustment at y 50 and x 120.5; under q 4 0 0 1 200 0 cm, a circle of radius 10 and a diagonal 3 wide with round caps
    (an elliptical pen, four times wider across than along y); 12 wide degenerate subpaths with round caps (dots: 350 80 m 350 80 l,
    370 80 m h), with butt caps (nothing: 350 40 m 350 40 l) and a lone trailing moveto (nothing)."""
    def chevron(x0: float, y0: float, w: float, h: float) -> bytes:
        return b"%s %s m %s %s l %s %s l" % (_num(x0), _num(y0), _num(x0 + w / 2), _num(y0 + h), _num(x0 + w), _num(y0))

    half = 60 * math.tan(math.radians(15))
    content = b"\n".join([
        b"14 w 0 J 0 j 1 0 0 RG " + chevron(25, 320, 90, 60) + b" S",
        b"1 J 1 j 0 1 0 RG " + chevron(155, 320, 90, 60) + b" S",
        b"2 J 2 j 0 0 1 RG " + chevron(285, 320, 90, 60) + b" S",
        b"0 J 0 j 0 G 8 w 4 M 40 %s m 100 275 l 40 %s l S" % (_num(275 - half), _num(275 + half)),
        b"3.5 M 40 %s m 100 230 l 40 %s l S" % (_num(230 - half), _num(230 + half)),
        b"10 M 6 w 0.5 0 0.5 RG 250 215 m 370 230 l 290 285 l h S",
        b"0 0 0.8 RG [12 6] 0 d 20 190 m 200 190 l S",
        b"[12 6] 9 d 20 175 m 200 175 l S",
        b"[6 3 9] -3 d 20 160 m 200 160 l S",
        b"1 J [0 12] 0 d 20 145 m 200 145 l S",
        b"2 J [0 12] 6 d 20 110 m 200 130 l S",
        b"0 J [30 10] 5 d 230 120 140 70 re S",
        b"[8 4] 0 d 1 J 240 105 m 280 85 340 125 380 105 c S",
        b"[] 0 d 0 J 0 G 0 w 10 90.3 m 90 90.3 l S 30.6 10 m 30.6 80 l S 40 10 m 90 60 l S " + _circle(65, 35, 15, clockwise=False) + b" S",
        b"1 w 100 70 m 180 70 l S 100.5 10 m 100.5 60 l S",
        b"q /GS0 gs 110 50 m 180 50 l S 120.5 10 m 120.5 40 l S Q",
        b"q 4 0 0 1 200 0 cm 3 w 0 0 0.6 RG " + _circle(10, 50, 10, clockwise=False) + b" S 1 J 2 10 m 28 85 l S Q",
        b"1 J 12 w 1 0 0 RG 350 80 m 350 80 l S 375 80 m h S 0 J 350 40 m 350 40 l S 1 J 375 40 m S",
    ]) + b"\n"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(mediabox=b"[0 0 400 400]", contents=4, resources=False,
                 extra=b" /Resources << /ExtGState << /GS0 << /Type /ExtGState /SA true >> >> >>")),
        (4, stream(b"", content)),
    ])


def gen_clipping_paths() -> bytes:
    """8.5.4 clipping path operators (W, W*) with 8.5.3.3 insideness, 8.4.2 q/Q restoring the clip, 8.10.1 form bounding-box clips.
    One 400 x 300 page, white background, each figure in its own q/Q. Top row: (A) nested clips: a counterclockwise circle of four c
    curves, centre (70, 225), radius 55, W n, then the rectangle 70 200 130 100 re W n, then a DeviceRGB red fill of the whole cell:
    only the part of the circle right of x = 70 and above y = 200 is red; (B) an even-odd clip: a pentagram at (200, 225), radius 55,
    W* n, then a DeviceRGB blue fill of 140 165 120 120: the five points are blue, the centre pentagon white; (C) a clip restored by
    Q: q 285 170 50 110 re W n, a DeviceRGB 0 0.6 0 fill of 270 200 120 50 (green only from x 285 to 335), Q, then a DeviceRGB
    0.5 0 0.5 bar 270 175 120 10 re f that is not clipped. Bottom row: (D) a clip applies after the paint of its path: two
    counterclockwise squares 20..120 and 45..95 filled with W* f in red (non-zero: solid), then a blue fill of the cell, which
    reaches only the even-odd ring; (E) form XObjects clipped to their bounding boxes: under 1 0 0 1 150 20 cm, form Fm (/BBox
    [0 0 100 100]) fills a DeviceRGB 0 0.5 0.5 circle of radius 60 at (50, 50) (cut by the box on four sides) and paints form In
    (/BBox [25 25 75 75]), which fills a DeviceRGB 1 0.5 0 triangle (0 0) (100 0) (50 100) cut to its box; (F) an oblique
    rectangle clip: under a 30 degree rotation about (330, 75), -40 -40 80 80 re W n, then eight vertical stripes 15 wide from
    x = -60, alternately DeviceRGB red and blue, cut to the turned square."""
    content = b"\n".join([
        b"q " + _circle(70, 225, 55, clockwise=False) + b" W n 70 200 130 100 re W n 1 0 0 rg 0 150 140 150 re f Q",
        b"q " + _star(200, 225, 55) + b" W* n 0 0 1 rg 140 165 120 120 re f Q",
        b"q 285 170 50 110 re W n 0 0.6 0 rg 270 200 120 50 re f Q 0.5 0 0.5 rg 270 175 120 10 re f",
        b"q 1 0 0 rg " + _square(20, 20, 120, 120, False) + b" " + _square(45, 45, 95, 95, False) + b" W* f 0 0 1 rg 0 0 140 140 re f Q",
        b"q 1 0 0 1 150 20 cm /Fm Do Q",
        b"q 0.866 0.5 -0.5 0.866 330 75 cm -40 -40 80 80 re W n "
        + b" ".join(b"%s rg %d -60 15 120 re f" % (b"1 0 0" if i % 2 == 0 else b"0 0 1", -60 + 15 * i) for i in range(8)) + b" Q",
    ]) + b"\n"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(mediabox=b"[0 0 400 300]", contents=4, resources=False, extra=b" /Resources << /XObject << /Fm 5 0 R >> >>")),
        (4, stream(b"", content)),
        (5, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << /XObject << /In 6 0 R >> >>",
                   b"0 0.5 0.5 rg " + _circle(50, 50, 60, clockwise=False) + b" f /In Do")),
        (6, stream(b"/Type /XObject /Subtype /Form /BBox [25 25 75 75]", b"1 0.5 0 rg 0 0 m 100 0 l 50 100 l h f")),
    ])


def gen_clip_before_path() -> bytes:
    """Broken (8.5.4 Table 60, 8.2 Figure 9): W and W* written BEFORE the path they clip, as pdf.js's clippath.pdf does, instead of
    between its last construction operator and n. One 200 x 100 page on white, each figure in q/Q. Left: W, then the square
    20 20 .. 80 80 (m l l l h), n, then a DeviceRGB red fill of the whole left half 0 0 100 100 re f: PDFium, pdf.js and poppler
    apply the pending W at the n, so only the square is red. Right: W*, then the counterclockwise squares 110 10 .. 190 90 and
    130 30 .. 170 70, n, then a DeviceRGB blue fill of the right half: even-odd, so only the ring between the squares is blue."""
    content = b"\n".join([
        b"q W " + _square(20, 20, 80, 80, False) + b" n 1 0 0 rg 0 0 100 100 re f Q",
        b"q W* " + _square(110, 10, 190, 90, False) + b" " + _square(130, 30, 170, 70, False) + b" n 0 0 1 rg 100 0 100 100 re f Q",
    ]) + b"\n"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(mediabox=b"[0 0 200 100]", contents=4)),
        (4, stream(b"", content)),
    ])


def gen_duplicate_images() -> bytes:
    """7.3.10, 7.5.3 (issue #634): one page painting three image XObjects that are the same baseline JPEG (``dct_gray_jpeg``,
    37 x 21 DeviceGray, 7.4.8) stored as three identical indirect objects, as a merge of documents that share a logo leaves them.
    A save that merges duplicates writes the image once."""
    gray = dct_gray_jpeg()
    image = b"/Type /XObject /Subtype /Image /Width 37 /Height 21 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /DCTDecode"
    return simple_file([
        (1, catalog()),
        (2, pages()),
        (3, page(contents=4, resources=False, extra=b" /Resources << /XObject << /Im0 5 0 R /Im1 6 0 R /Im2 7 0 R >> >>")),
        (4, stream(b"", b"q 148 0 0 84 72 600 cm /Im0 Do Q q 148 0 0 84 240 600 cm /Im1 Do Q q 148 0 0 84 408 600 cm /Im2 Do Q")),
        (5, stream(image, gray)),
        (6, stream(image, gray)),
        (7, stream(image, gray)),
    ], binary=True)


def gen_duplicate_font_subsets() -> bytes:
    """9.9.2, 9.7.4.2, 9.7.6, 9.10.3 (issue #731): three pages, as a merge of three documents leaves them, each showing text in its
    own subset of ``minimal_truetype()`` as a Type 0 font (Identity-H) over a CIDFontType2 whose CIDs are the program's glyph ids.
    Page 1: ``ABCDEF+BroadsideMinimal`` shows "H" (CID 1) from a subset of .notdef and H, CIDToGIDMap stream CID 1 -> 1. Page 2:
    ``GHIJKL+BroadsideMinimal`` shows "I" (CID 2) from a subset of .notdef and I, CIDToGIDMap stream CID 2 -> 1. Page 3:
    ``MNOPQR+BroadsideMinimal`` shows "HI" from the whole program with CIDToGIDMap /Identity. Every font has W and a ToUnicode
    CMap. A save that merges font subsets writes one font for the three pages."""
    codespace = b"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n"
    fonts = [
        (b"ABCDEF", [0, 1], b"\x00\x00\x00\x01", b"<0001>", b"1 [800]", b"1 beginbfchar\n<0001> <0048>\nendbfchar\n"),
        (b"GHIJKL", [0, 2], b"\x00\x00\x00\x00\x00\x01", b"<0002>", b"2 [400]", b"1 beginbfchar\n<0002> <0049>\nendbfchar\n"),
        (b"MNOPQR", None, None, b"<00010002>", b"1 [800 400]", b"2 beginbfchar\n<0001> <0048>\n<0002> <0049>\nendbfchar\n"),
    ]
    kids = [3 + 10 * index for index in range(len(fonts))]
    objects = [(1, catalog()), (2, pages(kids))]
    for index, (tag, keep, cid_map, shown, widths, mappings) in enumerate(fonts):
        n = 3 + 10 * index
        name = tag + b"+BroadsideMinimal"
        program, _ = minimal_truetype(keep)
        map_entry = b"/CIDToGIDMap %d 0 R" % (n + 7) if cid_map is not None else b"/CIDToGIDMap /Identity"
        objects += [
            (n, page(contents=n + 1, font=n + 2)),
            (n + 1, stream(b"", b"BT /F1 24 Tf 72 700 Td %s Tj ET" % shown)),
            (n + 2, b"<< /Type /Font /Subtype /Type0 /BaseFont /%s /Encoding /Identity-H /DescendantFonts [%d 0 R] "
                    b"/ToUnicode %d 0 R >>" % (name, n + 3, n + 6)),
            (n + 3, b"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /%s "
                    b"/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor %d 0 R "
                    b"/W [%s] %s >>" % (name, n + 4, widths, map_entry)),
            (n + 4, b"<< /Type /FontDescriptor /FontName /%s /Flags 4 /FontBBox [0 0 700 700] /ItalicAngle 0 "
                    b"/Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile2 %d 0 R >>" % (name, n + 5)),
            (n + 5, stream(b"/Length1 %d" % len(program), program)),
            (n + 6, to_unicode(codespace, mappings)),
        ]
        if cid_map is not None:
            objects.append((n + 7, stream(b"", cid_map)))
    return simple_file(objects, binary=True)


def gen_duplicate_simple_font_subsets() -> bytes:
    """9.9.2, 9.6.2, 9.6.3, 9.6.5, 9.9 Tables 124 and 125 (issue #731): two pages, as a merge of two documents leaves them, each
    showing three lines in its own copies of three simple fonts: a TrueType font over ``minimal_truetype()`` (WinAnsiEncoding,
    nonsymbolic), a Type 1 font over ``minimal_cff()`` (FontFile3 /Type1C, symbolic, no Encoding: the program's custom encoding,
    with subroutines, flex and an endchar accent) and a Type 1 font over ``minimal_type1()`` (FontFile, no Encoding: the built-in
    encoding, with Subrs, hint replacement and seac). Page 1 uses the ``AAAAAA+``, ``BBBBBB+`` and ``CCCCCC+`` subsets and shows
    "H", "HIO" and "H"; page 2 the ``DDDDDD+``, ``EEEEEE+`` and ``FFFFFF+`` subsets and shows "I", Aacute, "a" (A) and "S", and
    Aacute. A save that merges font subsets writes one font of each kind for both pages."""
    tt_program, _ = minimal_truetype()
    cff_program, cff_glyphs = minimal_cff()
    cff_widths = {code: advance for _, code, advance in cff_glyphs}
    cff_widths[0x61] = 600
    cff_first, cff_last = min(cff_widths), max(cff_widths)
    cff_w = b" ".join(b"%d" % cff_widths.get(c, 0) for c in range(cff_first, cff_last + 1))
    clear, cipher, fixed = minimal_type1()
    t1_program = clear + cipher + fixed
    t1_names = dict(T1_ENCODING)
    t1_width_of = {"H": 800, "I": 400, "O": 800, "F": 300, "E": 600, "T": 500, "A": 740, "Aacute": 740, "acute": 400}
    t1_first, t1_last = min(T1_TEXT), max(T1_TEXT)
    t1_w = b" ".join(b"%d" % t1_width_of.get(t1_names.get(c, ""), 0) for c in range(t1_first, t1_last + 1))
    shown = [(b"H", b"HIO", b"H"), (b"I", b"\xc1aS", b"I\xc1")]
    tags = [(b"AAAAAA", b"BBBBBB", b"CCCCCC"), (b"DDDDDD", b"EEEEEE", b"FFFFFF")]
    kids = [3 + 20 * index for index in range(2)]
    objects = [(1, catalog()), (2, pages(kids))]
    for index in range(2):
        n = 3 + 20 * index
        tt_name = tags[index][0] + b"+BroadsideMinimal"
        cff_name = tags[index][1] + b"+BroadsideCff"
        t1_name = tags[index][2] + b"+BroadsideT1"
        objects += [
            (n, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents %d 0 R /Resources << /Font << /F1 %d 0 R /F2 %d 0 R "
                b"/F3 %d 0 R >> >> >>" % (LETTER, n + 1, n + 2, n + 5, n + 8)),
            (n + 1, stream(b"", codes_content([("F1", shown[index][0]), ("F2", shown[index][1]), ("F3", shown[index][2])]))),
            (n + 2, b"<< /Type /Font /Subtype /TrueType /BaseFont /%s /FirstChar 72 /LastChar 73 /Widths [800 400] "
                    b"/Encoding /WinAnsiEncoding /FontDescriptor %d 0 R >>" % (tt_name, n + 3)),
            (n + 3, b"<< /Type /FontDescriptor /FontName /%s /Flags 32 /FontBBox [0 0 700 700] /ItalicAngle 0 /Ascent 800 "
                    b"/Descent -200 /CapHeight 700 /StemV 200 /FontFile2 %d 0 R >>" % (tt_name, n + 4)),
            (n + 4, stream(b"/Length1 %d" % len(tt_program), tt_program)),
            (n + 5, b"<< /Type /Font /Subtype /Type1 /BaseFont /%s /FirstChar %d /LastChar %d /Widths [%s] "
                    b"/FontDescriptor %d 0 R >>" % (cff_name, cff_first, cff_last, cff_w, n + 6)),
            (n + 6, b"<< /Type /FontDescriptor /FontName /%s /Flags 4 /FontBBox [0 0 700 850] /ItalicAngle 0 /Ascent 800 "
                    b"/Descent -200 /CapHeight 700 /StemV 200 /FontFile3 %d 0 R >>" % (cff_name, n + 7)),
            (n + 7, stream(b"/Subtype /Type1C", cff_program)),
            (n + 8, b"<< /Type /Font /Subtype /Type1 /BaseFont /%s /FirstChar %d /LastChar %d /Widths [%s] "
                    b"/FontDescriptor %d 0 R >>" % (t1_name, t1_first, t1_last, t1_w, n + 9)),
            (n + 9, b"<< /Type /FontDescriptor /FontName /%s /Flags 32 /FontBBox [0 -10 750 850] /ItalicAngle 0 "
                    b"/Ascent 850 /Descent -10 /CapHeight 700 /StemV 100 /FontFile %d 0 R >>" % (t1_name, n + 10)),
            (n + 10, stream(b"/Length1 %d /Length2 %d /Length3 %d" % (len(clear), len(cipher), len(fixed)), t1_program)),
        ]
    return simple_file(objects, binary=True)


def gen_redact_pii() -> bytes:
    """Personal data for search and redact (issue #633): an email address, a US Social Security number and a card number split
    across kerned TJ elements (9.4.3 Table 107), a card number broken across two lines, and an email address and a number in an
    invisible OCR-style layer (9.3.6 Table 104, mode 3). Every value is a reserved or test value: example.com, the SSN 123-45-6789
    and 078-05-1120, and the published test card numbers 4111 1111 1111 1111 and 5555 5555 5555 4444."""
    content = (
        b"BT /F1 14 Tf 72 720 Td (Customer record) Tj ET\n"
        b"BT /F1 11 Tf 72 690 Td [(Email: jane.d) -15 (oe@exam) 10 (ple.com) -30 ( \\(primary\\))] TJ ET\n"
        b"BT /F1 11 Tf 72 670 Td [(SSN: 123-4) -20 (5-6789)] TJ ET\n"
        b"BT /F1 11 Tf 72 650 Td [(Card: 4111 11) -10 (11 1111 1111)] TJ ET\n"
        b"BT /F1 11 Tf 72 630 Td (Backup card: 5555 5555) Tj 0 -14 Td (5555 4444 on file) Tj ET\n"
        b"BT 3 Tr /F1 11 Tf 72 560 Td (Scanned: ocr.copy@example.com 078-05-1120) Tj ET"
    )
    return text_file(stream(b"", content))


def gen_redact_mixed() -> bytes:
    """Area redaction over every kind of content (issue #624, 12.5.6.23 Table 195). Page 1 has one Redact annotation, a band from
    x 60 to 126 with no IC (so no overlay fill), and content that straddles its right edge: Helvetica text under a Span whose
    ActualText repeats it (14.9.4); a Type 0 font (Identity-H over CIDFontType2, 9.7.6.1); a Type 3 font of one square glyph (9.6.4);
    an 8 x 8 DeviceRGB Flate image with an 8 x 8 DeviceGray SMask (11.6.5.2); a 16 x 16 DeviceGray baseline JPEG (7.4.8); a 4 x 4
    DeviceGray inline image (8.9.7); a filled rectangle (8.5.3); and a form XObject (8.10.1) that page 2 paints too, whole."""
    font, _ = minimal_truetype()
    rgb = [[c for x in range(8) for c in (32 * x, 32 * y, 128)] for y in range(8)]
    alpha = [[255 - 16 * y for _ in range(8)] for y in range(8)]
    gray = [[16 * x for x in range(16)] for _ in range(16)]
    inline = bytes([0x30, 0x70, 0xB0, 0xF0] * 4)
    content = (
        b"/Span << /ActualText (Secret Public) >> BDC BT /F1 18 Tf 72 720 Td (Secret Public) Tj ET EMC\n"
        b"BT /F2 18 Tf 72 680 Td <000100020001000200010002> Tj ET\n"
        b"BT /F3 18 Tf 70 640 Td (aaaaa) Tj ET\n"
        b"q 80 0 0 80 90 520 cm /Im0 Do Q\n"
        b"q 80 0 0 80 90 420 cm /Im1 Do Q\n"
        b"q 80 0 0 80 90 320 cm BI /W 4 /H 4 /CS /G /BPC 8 ID " + inline + b" EI Q\n"
        b"0 0 1 rg 72 250 120 40 re f\n"
        b"q 1 0 0 1 72 120 cm /Fm0 Do Q"
    )
    page2 = b"BT /F1 18 Tf 72 720 Td (Page two paints the form whole) Tj ET\nq 1 0 0 1 72 600 cm /Fm0 Do Q"
    form = b"0.85 g 0 0 200 100 re f BT 0 g /F1 14 Tf 10 40 Td (Shared Secret) Tj ET"
    cid_tu = to_unicode(b"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n",
                        b"2 beginbfchar\n<0001> <0048>\n<0002> <0049>\nendbfchar\n")
    t3_tu = to_unicode(b"1 begincodespacerange\n<00> <FF>\nendcodespacerange\n", b"1 beginbfchar\n<61> <25A0>\nendbfchar\n")
    return simple_file([
        (1, catalog()),
        (2, pages([3, 4])),
        (3, page(contents=5, resources=False,
                 extra=b" /Resources << /Font << /F1 10 0 R /F2 11 0 R /F3 16 0 R >> /XObject << /Im0 20 0 R /Im1 22 0 R /Fm0 23 0 R >> >>"
                       b" /Annots [24 0 R]")),
        (4, page(contents=6, resources=False, extra=b" /Resources << /Font << /F1 10 0 R >> /XObject << /Fm0 23 0 R >> >>")),
        (5, stream(b"", content)),
        (6, stream(b"", page2)),
        (10, HELVETICA),
        (11, b"<< /Type /Font /Subtype /Type0 /BaseFont /BroadsideMinimal /Encoding /Identity-H /DescendantFonts [14 0 R] "
             b"/ToUnicode 15 0 R >>"),
        (12, b"<< /Type /FontDescriptor /FontName /BroadsideMinimal /Flags 4 /FontBBox [0 0 700 700] /ItalicAngle 0 "
             b"/Ascent 800 /Descent -200 /CapHeight 700 /StemV 200 /FontFile2 13 0 R >>"),
        (13, stream(b"/Length1 %d" % len(font), font)),
        (14, b"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /BroadsideMinimal "
             b"/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor 12 0 R "
             b"/CIDToGIDMap /Identity /DW 1000 /W [1 [800 400]] >>"),
        (15, cid_tu),
        (16, b"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 750 750] /FontMatrix [0.001 0 0 0.001 0 0]"
             b" /CharProcs << /square 17 0 R >> /Encoding << /Type /Encoding /Differences [97 /square] >>"
             b" /FirstChar 97 /LastChar 97 /Widths [1000] /ToUnicode 18 0 R >>"),
        (17, stream(b"", b"1000 0 0 0 750 750 d1 0 0 750 750 re f")),
        (18, t3_tu),
        (20, stream(b"/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 "
                    b"/SMask 21 0 R /Filter /FlateDecode", flate(pack_samples(rgb, 8)))),
        (21, stream(b"/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent 8 "
                    b"/Filter /FlateDecode", flate(pack_samples(alpha, 8)))),
        (22, stream(b"/Type /XObject /Subtype /Image /Width 16 /Height 16 /ColorSpace /DeviceGray /BitsPerComponent 8 "
                    b"/Filter /DCTDecode", jpeg_encode(16, 16, [gray], [(1, 1)]))),
        (23, stream(b"/Type /XObject /Subtype /Form /BBox [0 0 200 100] /Resources << /Font << /F1 10 0 R >> >>", form)),
        (24, b"<< /Type /Annot /Subtype /Redact /Rect [60 100 126 760] /QuadPoints [60 760 126 760 60 100 126 100] /F 4 >>"),
    ], binary=True)


def replace_program(kept: str | None) -> bytes:
    """A TrueType program whose cmap maps printable ASCII 32-126 to glyphs 1-95, each a rectangle of its own height, the space
    empty; with ``kept``, only those characters have outlines (the others are empty, as a subset that keeps glyph ids leaves them)."""
    glyphs = [TtfGlyph()]
    for code in range(32, 127):
        keep = code != 32 and (kept is None or chr(code) in kept)
        glyphs.append(ttf_rect(60, 0, 440, 500 + (code % 6) * 40) if keep else TtfGlyph())
    metrics = [(500, 0)] + [(500, 60)] * 95
    cmap = cmap_table([(3, 1, cmap_format4([(32, 126, 1 - 32, None)]))])
    return ttf_font(glyphs, metrics, len(metrics), cmap, post_table(0x00030000), "BroadsideReplace")


def gen_text_replace() -> bytes:
    """Find and replace in existing content (issue #641). Page 1: a heading in a kerned TJ (9.4.3 Table 107) and a total under a
    Span whose ActualText repeats it (14.9.4), both in /F1, a TrueType font with WinAnsiEncoding whose embedded program has
    outlines only for the characters the file shows (a subset, 9.9.2); a customer line in /F2, a Type 0 font (Identity-H,
    9.7.6.1) over the full program with CIDToGIDMap Identity (9.7.4.2) and a ToUnicode CMap for the shown codes only (9.10.3);
    and a form XObject (8.10) that page 2 paints too, showing a status in /F1."""
    shown = "Invoice No. 1234Total: 99 USDStatus: Draft"
    subset = replace_program(shown)
    full = replace_program(None)
    customer = "Customer: Jane Doe"
    codes = "".join("%04X" % (ord(c) - 31) for c in customer)
    used = sorted(set(customer))
    tu = to_unicode(b"1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n",
                    b"%d beginbfchar\n" % len(used)
                    + b"".join(b"<%04X> <%04X>\n" % (ord(c) - 31, ord(c)) for c in used) + b"endbfchar\n")
    widths = b" ".join([b"500"] * 95)
    content = (
        b"BT /F1 14 Tf 72 720 Td [(Invoice ) -40 (No. 1234)] TJ ET\n"
        b"BT /F2 12 Tf 72 690 Td <" + codes.encode() + b"> Tj ET\n"
        b"/Span << /ActualText (Total: 99 USD) >> BDC BT /F1 12 Tf 72 660 Td (Total: 99 USD) Tj ET EMC\n"
        b"q 1 0 0 1 72 600 cm /Fx Do Q"
    )
    resources = b"/Font << /F1 6 0 R /F2 9 0 R >> /XObject << /Fx 15 0 R >>"
    objects = [
        (1, catalog()),
        (2, pages([3, 4])),
        (3, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 5 0 R /Resources << %s >> >>" % (LETTER, resources)),
        (4, b"<< /Type /Page /Parent 2 0 R /MediaBox %s /Contents 14 0 R /Resources << %s >> >>" % (LETTER, resources)),
        (5, stream(b"", content)),
        (6, b"<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+BroadsideReplace /FirstChar 32 /LastChar 126 /Widths [" + widths
            + b"] /Encoding /WinAnsiEncoding /FontDescriptor 7 0 R >>"),
        (7, b"<< /Type /FontDescriptor /FontName /ABCDEF+BroadsideReplace /Flags 32 /FontBBox [0 0 500 740] /ItalicAngle 0 "
            b"/Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 8 0 R >>"),
        (8, stream(b"/Length1 %d" % len(subset), subset)),
        (9, b"<< /Type /Font /Subtype /Type0 /BaseFont /BroadsideReplace /Encoding /Identity-H /DescendantFonts [10 0 R] "
            b"/ToUnicode 13 0 R >>"),
        (10, b"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /BroadsideReplace "
             b"/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor 11 0 R /DW 500 "
             b"/CIDToGIDMap /Identity >>"),
        (11, b"<< /Type /FontDescriptor /FontName /BroadsideReplace /Flags 32 /FontBBox [0 0 500 740] /ItalicAngle 0 "
             b"/Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 12 0 R >>"),
        (12, stream(b"/Length1 %d" % len(full), full)),
        (13, tu),
        (14, stream(b"", b"q 1 0 0 1 72 600 cm /Fx Do Q")),
        (15, stream(b"/Type /XObject /Subtype /Form /BBox [0 -5 300 20] /Resources << /Font << /F1 6 0 R >> >>",
                    b"BT /F1 12 Tf 0 0 Td (Status: Draft) Tj ET")),
    ]
    return simple_file(objects, binary=True)


FILES = {
    "empty-page.pdf": gen_empty_page,
    "pdf20-header.pdf": gen_pdf20_header,
    "text-standard14.pdf": gen_text_standard14,
    "text-truetype-embedded.pdf": gen_text_truetype_embedded,
    "text-render-modes.pdf": gen_text_render_modes,
    "text-rotated.pdf": gen_text_rotated,
    "text-standard14-differences.pdf": gen_text_standard14_differences,
    "text-standard14-winansi-quirks.pdf": gen_text_standard14_winansi_quirks,
    "text-standard14-macroman.pdf": gen_text_standard14_macroman,
    "text-standard14-symbol.pdf": gen_text_standard14_symbol,
    "text-standard14-symbol-differences.pdf": gen_text_standard14_symbol_differences,
    "text-standard14-zapfdingbats.pdf": gen_text_standard14_zapfdingbats,
    "text-standard14-widths.pdf": gen_text_standard14_widths,
    "text-standard14-alias.pdf": gen_text_standard14_alias,
    "text-nonembedded-substitute.pdf": gen_text_nonembedded_substitute,
    "text-type1-symbolic-noencoding.pdf": gen_text_type1_symbolic_noencoding,
    "text-truetype-composite.pdf": gen_text_truetype_composite,
    "text-truetype-symbolic.pdf": gen_text_truetype_symbolic,
    "text-truetype-macroman.pdf": gen_text_truetype_macroman,
    "text-truetype-loca-long.pdf": gen_text_truetype_loca_long,
    "text-cff-embedded.pdf": gen_text_cff_embedded,
    "text-opentype-cff-embedded.pdf": gen_text_opentype_cff_embedded,
    "text-type1-embedded.pdf": gen_text_type1_embedded,
    "text-cid-identity-h.pdf": gen_text_cid_identity_h,
    "text-cid-identity-v.pdf": gen_text_cid_identity_v,
    "text-lines-rotated.pdf": gen_text_lines_rotated,
    "text-tagged-replacements.pdf": gen_text_tagged_replacements,
    "text-tagged-spanning.pdf": gen_text_tagged_spanning,
    "text-tagged-spanning-image.pdf": gen_text_tagged_spanning_image,
    "text-cid-embedded-cmap.pdf": gen_text_cid_embedded_cmap,
    "text-cidcff-predefined-cmap.pdf": gen_text_cidcff_predefined_cmap,
    "text-cid-nonembedded.pdf": gen_text_cid_nonembedded,
    "text-tounicode-bf.pdf": gen_text_tounicode_bf,
    "text-glyph-names.pdf": gen_text_glyph_names,
    "xref-stream.pdf": gen_xref_stream,
    "object-stream.pdf": gen_object_stream,
    "incremental-update.pdf": gen_incremental_update,
    "hybrid-xref.pdf": gen_hybrid_xref,
    "flate-stream.pdf": gen_flate_stream,
    "lzw-stream.pdf": gen_lzw_stream,
    "ascii85-stream.pdf": gen_ascii85_stream,
    "asciihex-stream.pdf": gen_asciihex_stream,
    "runlength-stream.pdf": gen_runlength_stream,
    "filter-chain.pdf": gen_filter_chain,
    "png-predictor.pdf": gen_png_predictor,
    "encrypted-rc4-40.pdf": lambda: gen_encrypted_legacy("encrypted-rc4-40", 2, b"RC4 40-bit (R2)"),
    "encrypted-rc4-128.pdf": lambda: gen_encrypted_legacy("encrypted-rc4-128", 3, b"RC4 128-bit (R3)"),
    "encrypted-aes-128.pdf": lambda: gen_encrypted_legacy("encrypted-aes-128", 4, b"AES-128 (R4)"),
    "encrypted-aes-256.pdf": gen_encrypted_aes_256,
    "encrypted-rc4-40-r3.pdf": lambda: gen_encrypted_legacy("encrypted-rc4-40-r3", 3, b"RC4 40-bit (R3)", n=5),
    "encrypted-crypt-filters.pdf": gen_encrypted_crypt_filters,
    "encrypted-aes-gcm.pdf": gen_encrypted_aes_gcm,
    "encrypted-mac.pdf": gen_encrypted_mac,
    "encrypted-mac-sha3.pdf": lambda: gen_encrypted_mac(
        "encrypted-mac-sha3", b"Integrity MAC SHA3-256 (R6)", OID_SHA3_256, hashlib.sha3_256),
    "encrypted-empty-owner-password.pdf": gen_encrypted_empty_owner_password,
    "encrypted-embedded-file-open.pdf": gen_encrypted_embedded_file_open,
    "encrypted-custom-handler.pdf": gen_encrypted_custom_handler,
    "encrypted-user-password.pdf": gen_encrypted_user_password,
    "encrypted-rc4-user-password.pdf": gen_encrypted_rc4_user_password,
    "encrypted-mac-tampered.pdf": gen_encrypted_mac_tampered,
    "encrypted-owner-key-variant.pdf": lambda: gen_encrypted_legacy(
        "encrypted-owner-key-variant", 3, b"RC4 40-bit (R3), qpdf owner key", n=5, rehash_first_n=True),
    "encrypted-rc4-length-missing.pdf": lambda: gen_encrypted_legacy(
        "encrypted-rc4-length-missing", 3, b"RC4 128-bit (R3), no Length", omit_length=True),
    "broken-xref-offsets.pdf": gen_broken_xref_offsets,
    "missing-endobj.pdf": gen_missing_endobj,
    "wrong-stream-length.pdf": gen_wrong_stream_length,
    "no-xref.pdf": gen_no_xref,
    "startxref-wrong.pdf": gen_startxref_wrong,
    "xref-entry-beyond-size.pdf": gen_xref_entry_beyond_size,
    "xref-comment.pdf": gen_xref_comment,
    "xref-line-malformed.pdf": gen_xref_line_malformed,
    "xrefstm-offset-wrong.pdf": gen_xrefstm_offset_wrong,
    "startxref-last-damaged.pdf": gen_startxref_last_damaged,
    "inline-image.pdf": gen_inline_image,
    "page-tree-inherited.pdf": gen_page_tree_inherited,
    "annotations-link.pdf": gen_annotations_link,
    "annotations-subtypes.pdf": gen_annotations_subtypes,
    "annotations-appearance.pdf": gen_annotations_appearance,
    "annotations-nozoom.pdf": gen_annotations_nozoom,
    "annotations-malformed.pdf": gen_annotations_malformed,
    "text-type1-pfb.pdf": gen_text_type1_pfb,
    "text-type1-hex-eexec.pdf": gen_text_type1_hex_eexec,
    "text-type1-bad-lengths.pdf": gen_text_type1_bad_lengths,
    "outline.pdf": gen_outline,
    "name-tree-dests.pdf": gen_name_tree_dests,
    "metadata-xmp.pdf": gen_metadata_xmp,
    "metadata-xmp-forms.pdf": gen_metadata_xmp_forms,
    "info-dictionary.pdf": gen_info_dictionary,
    "viewer-preferences.pdf": gen_viewer_preferences,
    "catalog-version-extensions.pdf": gen_catalog_version_extensions,
    "page-labels.pdf": gen_page_labels,
    "name-tree-deep.pdf": gen_name_tree_deep,
    "number-tree-deep.pdf": gen_number_tree_deep,
    "name-tree-broken.pdf": gen_name_tree_broken,
    "tagged-structure.pdf": gen_tagged_structure,
    "layout-tagged.pdf": gen_layout_tagged,
    "layout-two-column-tagged.pdf": gen_layout_two_column_tagged,
    "layout-two-column-untagged.pdf": gen_layout_two_column_untagged,
    "layout-three-column.pdf": gen_layout_three_column,
    "layout-headings-lists.pdf": gen_layout_headings_lists,
    "layout-tables.pdf": gen_layout_tables,
    "layout-figures.pdf": gen_layout_figures,
    "layout-type3-shows.pdf": gen_layout_type3_shows,
    **borderless_files(),
    **data_extraction_files(),
    "destinations-all.pdf": gen_destinations_all,
    "outline-full.pdf": gen_outline_full,
    "outline-broken.pdf": gen_outline_broken,
    "functions.pdf": gen_functions,
    "optional-content.pdf": gen_optional_content,
    "optional-content-pages.pdf": gen_optional_content_pages,
    "optional-content-pattern.pdf": gen_optional_content_pattern,
    "optional-content-type3.pdf": gen_optional_content_type3,
    "embedded-files.pdf": gen_embedded_files,
    "collection-portfolio.pdf": gen_collection_portfolio,
    "collection-folders-nested.pdf": gen_collection_folders_nested,
    "associated-files.pdf": gen_associated_files,
    "factur-x-minimal.pdf": gen_factur_x_minimal,
    "encrypted-wrapper.pdf": gen_encrypted_wrapper,
    "object-metadata.pdf": gen_object_metadata,
    "declarations.pdf": gen_declarations,
    "actions-all.pdf": gen_actions_all,
    "actions-preserved.pdf": gen_actions_preserved,
    "acroform-fields.pdf": gen_acroform_fields,
    "acroform-filling.pdf": gen_acroform_filling,
    "acroform-xfa.pdf": gen_acroform_xfa,
    "xfa-hybrid.pdf": gen_xfa_hybrid,
    "xfa-single-stream.pdf": gen_xfa_single_stream,
    "form-calculated.pdf": gen_form_calculated,
    "form-data.fdf": gen_form_data_fdf,
    "form-data.xfdf": gen_form_data_xfdf,
    "ocr-page.hocr": gen_ocr_page_hocr,
    "ocr-page.alto.xml": gen_ocr_page_alto,
    "svg-features.svg": gen_svg_features,
    "svg-styled.svg": gen_svg_styled,
    "colorspace-families.pdf": gen_colorspace_families,
    "color-operators.pdf": gen_color_operators,
    "default-colorspaces.pdf": gen_default_colorspaces,
    "separation-special.pdf": gen_separation_special,
    "icc-rgb-matrix.pdf": gen_icc_rgb_matrix,
    "icc-lut.pdf": gen_icc_lut,
    "output-intent-cmyk.pdf": gen_output_intent_cmyk,
    "rendering-intents.pdf": gen_rendering_intents,
    "form-xobject-nested.pdf": gen_form_xobject_nested,
    "extgstate-params.pdf": gen_extgstate_params,
    "transparency-blend-modes.pdf": gen_transparency_blend_modes,
    "transfer-functions.pdf": gen_transfer_functions,
    "overprint.pdf": gen_overprint,
    "transparency-groups.pdf": gen_transparency_groups,
    "transparency-soft-masks.pdf": gen_transparency_soft_masks,
    "marked-content.pdf": gen_marked_content,
    "image-stencil-mask.pdf": gen_image_stencil_mask,
    "image-explicit-mask.pdf": gen_image_explicit_mask,
    "image-color-key-mask.pdf": gen_image_color_key_mask,
    "image-smask.pdf": gen_image_smask,
    "image-smask-matte.pdf": gen_image_smask_matte,
    "image-1bpc.pdf": gen_image_1bpc,
    "image-2bpc.pdf": gen_image_2bpc,
    "image-4bpc-indexed.pdf": gen_image_4bpc_indexed,
    "image-16bpc.pdf": gen_image_16bpc,
    "image-decode-inverted.pdf": gen_image_decode_inverted,
    "image-alternates.pdf": gen_image_alternates,
    "image-oversampled.pdf": gen_image_oversampled,
    "compare-old.pdf": gen_compare_old,
    "compare-new.pdf": gen_compare_new,
    "compare-original.pdf": gen_compare_original,
    "compare-revised.pdf": gen_compare_revised,
    "jpx-lossless.pdf": gen_jpx_lossless,
    "jpx-subsampled.pdf": gen_jpx_subsampled,
    "jpx-smask-in-data.pdf": gen_jpx_smask_in_data,
    "jpx-fragmented.pdf": gen_jpx_fragmented,
    "inline-image-filters.pdf": gen_inline_image_filters,
    "inline-image-ei-in-data.pdf": gen_inline_image_ei_in_data,
    "dct-baseline.pdf": gen_dct_baseline,
    "dct-progressive.pdf": gen_dct_progressive,
    "dct-cmyk.pdf": gen_dct_cmyk,
    "shading-type1-function.pdf": gen_shading_type1,
    "shading-type2-axial.pdf": gen_shading_type2,
    "shading-type3-radial.pdf": gen_shading_type3,
    "shading-type4-freeform.pdf": gen_shading_type4,
    "shading-type5-lattice.pdf": gen_shading_type5,
    "shading-type6-coons.pdf": gen_shading_type6,
    "shading-type7-tensor.pdf": gen_shading_type7,
    "pattern-tiling-colored.pdf": gen_pattern_tiling_colored,
    "pattern-tiling-uncolored.pdf": gen_pattern_tiling_uncolored,
    "pattern-shading-axial.pdf": gen_pattern_shading,
    "pattern-in-form.pdf": gen_pattern_in_form,
    "shading-radial-cases.pdf": gen_shading_radial_cases,
    "text-type3.pdf": gen_text_type3,
    "pattern-recursive.pdf": gen_pattern_recursive,
    "shading-mesh-truncated.pdf": gen_shading_mesh_truncated,
    "text-type3-recursive.pdf": gen_text_type3_recursive,
    "ccitt-g3-1d.pdf": gen_ccitt_g3_1d,
    "ccitt-g3-1d-eol-align.pdf": gen_ccitt_g3_1d_eol_align,
    "ccitt-g3-2d.pdf": gen_ccitt_g3_2d,
    "ccitt-g4.pdf": gen_ccitt_g4,
    "ccitt-g4-no-eob.pdf": gen_ccitt_g4_no_eob,
    "ccitt-g4-align.pdf": gen_ccitt_g4_align,
    "ccitt-blackis1-mask.pdf": gen_ccitt_blackis1_mask,
    "ccitt-inline.pdf": gen_ccitt_inline,
    "ccitt-g3-damaged.pdf": gen_ccitt_g3_damaged,
    "ccitt-g4-truncated.pdf": gen_ccitt_g4_truncated,
    "jbig2-generic.pdf": gen_jbig2_generic,
    "jbig2-generic-mmr.pdf": gen_jbig2_generic_mmr,
    "jbig2-annex-h.pdf": gen_jbig2_annex_h,
    "paths-fill-rules.pdf": gen_paths_fill_rules,
    "page-rotation.pdf": gen_page_rotation,
    "paths-strokes.pdf": gen_paths_strokes,
    "clipping-paths.pdf": gen_clipping_paths,
    "clip-before-path.pdf": gen_clip_before_path,
    "duplicate-images.pdf": gen_duplicate_images,
    "duplicate-font-subsets.pdf": gen_duplicate_font_subsets,
    "duplicate-simple-font-subsets.pdf": gen_duplicate_simple_font_subsets,
    "redact-pii.pdf": gen_redact_pii,
    "redact-mixed.pdf": gen_redact_mixed,
    "text-replace.pdf": gen_text_replace,
    "pdfa4e-3d.pdf": gen_pdfa4e_3d,
    "measure-viewport.pdf": gen_measure_viewport,
}


def self_test() -> None:
    """Known-answer tests for the codecs and ciphers implemented above."""
    # 7.4.4.2 Table 7 / the packed example that follows it
    assert lzw_encode(bytes([45, 45, 45, 45, 45, 65, 45, 45, 45, 66])) == bytes.fromhex("800B6050220C0C8501")
    # ASCII85: the classic 'Man ' example
    assert ascii85_encode(b"Man ") == b"9jqo^~>"
    assert runlength_encode(b"aaaab") == b"\xfda\x00b\x80"
    # FIPS-197 Appendix C known answers
    k128 = bytes(range(16))
    k256 = bytes(range(32))
    pt = bytes.fromhex("00112233445566778899aabbccddeeff")
    assert aes_ecb_encrypt_block(k128, pt) == bytes.fromhex("69c4e0d86a7b0430d8cdb78070b4c55a")
    assert aes_ecb_encrypt_block(k256, pt) == bytes.fromhex("8ea2b7ca516745bfeafc49904b496089")
    # RC4 known answer (key "Key", plaintext "Plaintext")
    assert rc4(b"Key", b"Plaintext") == bytes.fromhex("BBF316E8D940AF0AD3")
    # GCM: the McGrew-Viega test cases 13 and 14 (AES-256, 96-bit zero IV, no AAD)
    assert gcm_encrypt(bytes(32), bytes(12), b"") == (b"", bytes.fromhex("530f8afbc74536b9a963b4f1c4cb738b"))
    assert gcm_encrypt(bytes(32), bytes(12), bytes(16)) == (
        bytes.fromhex("cea7403d4d606b6e074ec5d3baf39d18"), bytes.fromhex("d0d1c8a799996bf0265b98b5d48ab919"))
    # RFC 3394 4.6: wrap 256 bits of key data with a 256-bit KEK
    assert aes_key_wrap(bytes(range(32)), bytes.fromhex(
        "00112233445566778899AABBCCDDEEFF000102030405060708090A0B0C0D0E0F")) == bytes.fromhex(
        "28C9F404C4B810F4CBCCB35CFB87F8263F5786E2D80ED326CBC7F0E71A99F43BFB988B9B7A02DD21")
    # Type 1 Font Format 7.3: the charstring of the letter C (6.6), encrypted with four zero bytes (r = 4330)
    c_plain = bytes.fromhex("BDF9B40D8BEF038BEF01F8ECEF018B16F95006EF07FCEC06F88807F8EC06EF07FD5006090E")
    c_cipher = bytes.fromhex("10BF31704FAB5B1F03F9B68B1F39A66521B1841F1481697F8E12B7F7DDD6E3D7248D965B1CD45E2114")
    assert t1_encrypt(bytes(4) + c_plain, 4330) == c_cipher
    assert t1_charstring("50 800 hsbw 0 100 vstem 0 100 hstem 600 100 hstem 0 hmoveto 700 hlineto 100 vlineto "
                         "-600 hlineto 500 vlineto 600 hlineto 100 vlineto -700 hlineto closepath endchar") == c_plain
    # TN 5015 section 6 errata: the corrected eexec text of the Symbol font begins its Private dictionary
    assert t1_decrypt(bytes.fromhex("a8686bfddf470dd119f86e1b8e5b290ae7d910e9317a36f6768d8de89e7ed5b8"), 55665)[4:] \
        == b"dup /Private 13 dict dup beg"
    # RFC 5869 A.1
    assert hkdf_sha256(b"\x0b" * 22, bytes(range(13)), bytes(range(0xF0, 0xFA)), 42) == bytes.fromhex(
        "3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865")
    # 8.9.3 sample packing: MSB first, rows padded to a byte with 1 bits, 16-bit big-endian
    assert pack_samples([[1, 0, 1]], 1) == bytes([0b10111111])
    assert pack_samples([[3, 0, 1, 2, 3]], 2) == bytes([0xC6, 0xFF])
    assert pack_samples([[0x12FF]], 16) == bytes([0x12, 0xFF])
    # T.81 Annex K: the typical tables hold 12 DC and 162 AC symbols; the first luminance DC code is 00 (Table K.3)
    for bits, values in (JPEG_DC_LUMA, JPEG_DC_CHROMA, JPEG_AC_LUMA, JPEG_AC_CHROMA):
        assert sum(bits) == len(values) and len(set(values)) == len(values)
    assert len(JPEG_AC_LUMA[1]) == len(JPEG_AC_CHROMA[1]) == 162
    assert jpeg_huffman_codes(JPEG_DC_LUMA)[0] == (0, 2) and jpeg_huffman_codes(JPEG_AC_LUMA)[0x00] == (0b1010, 4)
    # T.81 A.3.3: a flat block of 100 has F(0,0) = 1/4 x 1/2 x 64 x 100 = 800 and no AC energy
    assert jpeg_fdct_quantize([100] * 64, [1] * 64) == [800] + [0] * 63
    # CCITT (T.4 Tables 2-3): prefix-free code tables (EOL included); an all-white 1728 line in 1-D is make-up 1728 + white 0,
    # in 2-D against a white reference V(0); a line starting black begins with white 0.
    for table in (CCITT_WHITE_TERM + CCITT_WHITE_MAKEUP + CCITT_EXT_MAKEUP, CCITT_BLACK_TERM + CCITT_BLACK_MAKEUP + CCITT_EXT_MAKEUP):
        codes = table + [CCITT_EOL]
        assert all(a == b or not b.startswith(a) for a in codes for b in codes)
    assert ccitt_encode_1d([False] * 1728) == "010011011" + "00110101"
    assert ccitt_encode_2d([False] * 1728, [False] * 1728) == "1"
    assert ccitt_encode_1d([True] * 3 + [False] * 5) == "00110101" + "10" + "1100"
    assert ccitt_run_codes(2624 + 2560, False) == "000000011111" * 2 + "11011" + "00110101"
    # T.800 J.11: the worked example's samples re-encode to its codestream, except the last byte of each of the two codeword
    # segments (offsets 90 and 97), where its encoder used a shorter termination than C.2.9 FLUSH; both decode alike.
    j11 = bytes.fromhex(
        "FF4FFF510029000000000001000000090000000000000000000000010000000900000000000000000001070101FF5C00074040484850"
        "FF52000C00000001000104040001FF90000A00000000001E0001FF93C7D40C018F0DC8755DC07C21800FB176FFD9")
    ours = j2k_codestream([[[v] for v in [101, 103, 104, 105, 96, 97, 96, 102, 109]]], 8, 1, mct=False)
    assert len(ours) == len(j11) and (ours[90], ours[97]) == (0x7F, 0x7F)
    assert ours[:90] == j11[:90] and ours[91:97] == j11[91:97] and ours[98:] == j11[98:]
    # T.88 H.2: the arithmetic coder test sequence (one context, I = 0, MPS = 0) encodes to the listed 30 bytes once the 0xFF 0xAC
    # marker JBIG2 generic regions end with is appended.
    h2 = bytes.fromhex("00020051000000C00352872AAAAAAAAA82C02000FCD79EF6BF7FED904F46A3BF")
    mq, cx = MqEncoder(), [0]
    for bit in (b >> (7 - i) & 1 for b in h2 for i in range(8)):
        mq.encode(cx, 0, bit)
    assert mq.flush() + b"\xff\xac" == bytes.fromhex("84C73BFCE1A1430402200000410DBB86F4317FFF88FF37471ADB6ADFFFAC")


def main(argv: list[str]) -> int:
    self_test()
    out_dir = argv[1] if len(argv) > 1 else os.path.dirname(os.path.abspath(__file__))
    for name, gen in FILES.items():
        data = gen()
        os.makedirs(os.path.dirname(os.path.join(out_dir, name)), exist_ok=True)
        with open(os.path.join(out_dir, name), "wb") as fh:
            fh.write(data)
        print("%-28s %6d bytes" % (name, len(data)))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
