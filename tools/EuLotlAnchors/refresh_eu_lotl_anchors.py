#!/usr/bin/env python3
"""Checks Broadside.Signatures.EuTrust's anchors against the EU list of trusted lists (LOTL) and the Official Journal (issue #815).

The LOTL names the latest Official Journal of the European Union (OJEU) notice that publishes its signing certificates as the first
OJEU address in its SchemeInformationURI; pivot LOTLs issued after that notice are listed before it. This script:

  1. fetches the LOTL and reads that notice reference, any later pivot LOTLs, and the digest of the certificate that signed it;
  2. compares them with src/Broadside.Signatures.EuTrust/PdfEuLotlAnchors.Notice.g.cs;
  3. when the notice is new, fetches it from the Publications Office of the EU, reads the SHA-256 digests it prints, checks each
     against the SHA-256 of the PEM certificate its annex gives, and (with --write) rewrites the package's notice file, its
     THIRD-PARTY-NOTICES.txt and version, and the recorded LOTL the tests verify.

Exit codes: 0 up to date (or updated with --write), 1 a new notice exists (without --write), 2 something needs a person: a pivot LOTL
changed the certificates after the latest notice (#816), the LOTL's signer is not in the set, or a source could not be read or parsed.

Standard library only. Usage:
  python3 -I tools/EuLotlAnchors/refresh_eu_lotl_anchors.py [--write] [--root .] [--lotl FILE] [--notice FILE]
"""

from __future__ import annotations

import argparse
import base64
import datetime
import hashlib
import html
import re
import sys
import urllib.request
import xml.etree.ElementTree as ET
from pathlib import Path

LOTL_URL = "https://ec.europa.eu/tools/lotl/eu-lotl.xml"
NOTICE_RESOURCE = "https://publications.europa.eu/resource/oj/{cellar}"
USER_AGENT = "Broadside-EuLotlAnchors/1.0"
TSL = "{http://uri.etsi.org/02231/v2#}"
DS = "{http://www.w3.org/2000/09/xmldsig#}"
MAX_BYTES = 16 * 1024 * 1024

PACKAGE = Path("src/Broadside.Signatures.EuTrust")
NOTICE_SOURCE = PACKAGE / "PdfEuLotlAnchors.Notice.g.cs"
NOTICES = PACKAGE / "THIRD-PARTY-NOTICES.txt"
PROJECT = PACKAGE / "Broadside.Signatures.EuTrust.csproj"
RECORDED_LOTL = Path("tests/Broadside.Tests/Signatures/Data/eu-lotl.xml")


class NeedsAPerson(Exception):
    """A difference the script must not resolve by itself."""


def fetch(url: str, accept: str) -> bytes:
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": accept, "Accept-Language": "eng"})
    with urllib.request.urlopen(request, timeout=120) as response:  # noqa: S310 (fixed https addresses)
        body = response.read(MAX_BYTES + 1)
    if len(body) > MAX_BYTES:
        raise NeedsAPerson(f"{url} is larger than {MAX_BYTES} bytes")
    return body


def sha256_hex(der: bytes) -> str:
    return hashlib.sha256(der).hexdigest()


def notice_reference(url: str) -> str | None:
    """C/2026/1944 for https://eur-lex.europa.eu/eli/C/2026/1944/oj; None for an address of another form."""
    match = re.search(r"eur-lex\.europa\.eu/eli/C/(\d{4})/(\d+)/oj", url)
    return f"C/{match.group(1)}/{int(match.group(2))}" if match else None


def read_lotl(lotl: bytes) -> dict:
    root = ET.fromstring(lotl)
    info = root.find(f"{TSL}SchemeInformation")
    if info is None:
        raise NeedsAPerson("the LOTL has no SchemeInformation")
    sequence = (info.findtext(f"{TSL}TSLSequenceNumber") or "").strip()
    uris = [(uri.text or "").strip() for uri in info.findall(f"{TSL}SchemeInformationURI/{TSL}URI")]
    ojeu = [i for i, uri in enumerate(uris) if "eur-lex.europa.eu" in uri]
    if not ojeu:
        raise NeedsAPerson("the LOTL's SchemeInformationURI names no Official Journal notice")
    latest = uris[ojeu[0]]
    reference = notice_reference(latest)
    if reference is None:
        raise NeedsAPerson(f"the latest Official Journal address in the LOTL, {latest}, is not an ELI address of a C-series notice")
    pivots = [uri for uri in uris[: ojeu[0]] if "pivot" in uri.lower()]
    signature = root.find(f"{DS}Signature")
    certificate = signature.findtext(f"{DS}KeyInfo/{DS}X509Data/{DS}X509Certificate") if signature is not None else None
    if not certificate:
        raise NeedsAPerson("the LOTL's signature carries no certificate in KeyInfo")
    signer = sha256_hex(base64.b64decode(re.sub(r"\s", "", certificate)))
    return {"sequence": sequence, "notice": reference, "location": latest, "pivots": pivots, "signer": signer}


def read_package(root: Path) -> dict:
    text = (root / NOTICE_SOURCE).read_text(encoding="utf-8")
    reference = re.search(r'Reference = "([^"]+)"', text)
    digests = re.findall(r'"([0-9a-f]{64})"', text)
    if reference is None or not digests:
        raise NeedsAPerson(f"{NOTICE_SOURCE} has no reference or digests")
    return {"notice": reference.group(1), "digests": digests}


def read_notice(xhtml: bytes, reference: str) -> dict:
    text = html.unescape(re.sub(r"<[^>]+>", " ", xhtml.decode("utf-8")))
    text = re.sub(r"\s+", " ", text).replace("’", "'").replace("‘", "'")
    head = re.search(rf"C series {re.escape(reference)} (\d{{1,2}})\.(\d{{1,2}})\.(\d{{4}}) (.*?) \({re.escape(reference)}\)", text)
    if head is None:
        raise NeedsAPerson(f"the notice text does not start with 'C series {reference} <date> <title> ({reference})'")
    published = datetime.date(int(head.group(3)), int(head.group(2)), int(head.group(1)))
    title = head.group(4).strip()
    digests = ["".join(found.split()).lower() for found in re.findall(r"SHA-256 digest \(hexadecimal\) value: ((?:[0-9A-Fa-f]{2} ?){32})", text)]
    pems = re.findall(r"-----BEGIN CERTIFICATE-----(.*?)-----END CERTIFICATE-----", text)
    certificates = [sha256_hex(base64.b64decode(re.sub(r"\s", "", pem))) for pem in pems]
    if not digests:
        raise NeedsAPerson("the notice prints no SHA-256 digest")
    if len(set(digests)) != len(digests) or sorted(digests) != sorted(certificates):
        raise NeedsAPerson(f"the notice's SHA-256 digests {digests} do not match its annex certificates {certificates}")
    replaces = re.search(r"replaces the information published in (OJ C .*?, p\. \d+)", text)
    return {"published": published, "title": title, "digests": digests, "replaces": replaces.group(1) if replaces else None}


def cellar_name(reference: str) -> str:
    _, year, number = reference.split("/")
    return f"C_{year}{int(number):05d}"


def xml_text(value: str) -> str:
    return value.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def render_source(reference: str, location: str, notice: dict) -> str:
    published = notice["published"]
    replaces = f', which replaces {notice["replaces"]}' if notice["replaces"] else ""
    digests = "".join(f'        "{digest}",\n' for digest in notice["digests"])
    return f"""// <auto-generated>
// Written by tools/EuLotlAnchors/refresh_eu_lotl_anchors.py from the Official Journal of the European Union notice below; do not edit by
// hand. The digests are those the notice prints in section 1 ("SHA-256 digest (hexadecimal) value"), each checked against the SHA-256
// of the PEM certificate the notice's annex gives for it.
// </auto-generated>

namespace Broadside.Signatures;

/// <summary>
/// The SHA-256 digests of the certificates allowed to sign the European Commission's list of trusted lists, as the Official Journal of
/// the European Union publishes them, and the notice they come from: {reference} of {published.day} {published.strftime("%B")} {published.year}
/// ("{xml_text(notice["title"])}"){xml_text(replaces)}.
/// Apply them with <see cref="EuTrustTrustedListOptionsExtensions.UseEuLotlAnchors"/>.
/// </summary>
/// <remarks>
/// <para>
/// ETSI TS 119 612 Annex A.1, note 4 (the list of trusted lists is validated after checking that the digest of its signer's certificate
/// "maps one of the digests" published in the Official Journal) and §5.3.13. ISO 32000-2 §12.8.3.3.1 and §12.8.3.4.
/// </para>
/// <para>
/// This set is only as current as the package release that carries it. When the Commission publishes a new notice, a release with the
/// new set follows; until you upgrade, a list signed by a certificate that only the new notice names is refused (it fails closed), and a
/// certificate the Commission withdraws stays trusted. The data is the European Commission's, reused under its reuse policy
/// (Commission Decision 2011/833/EU); see the package's <c>THIRD-PARTY-NOTICES.txt</c>.
/// </para>
/// </remarks>
public static partial class PdfEuLotlAnchors
{{
    private const string Reference = "{reference}";

    private const int PublishedYear = {published.year};

    private const int PublishedMonth = {published.month};

    private const int PublishedDay = {published.day};

    private const string Location = "{location}";

    private static readonly string[] Digests =
    [
{digests}    ];
}}
"""


def render_notices(reference: str, location: str, notice: dict, sequence: str) -> str:
    published = notice["published"]
    title = notice["title"]
    return f"""Broadside.Signatures.EuTrust third-party notices
================================================

Broadside is licensed under the MIT License (LICENSE). This package also carries data published by the European Union.


EU list of trusted lists: signing-certificate digests
-----------------------------------------------------

Used for:  PdfEuLotlAnchors.SigningCertificateDigests and PdfTrustedListOptions.UseEuLotlAnchors(): the SHA-256 digests of the
           certificates allowed to sign the European Commission's list of trusted lists (LOTL).
Source:    European Commission, "{title}" ({reference}),
           Official Journal of the European Union, C series, {published.day}.{published.month}.{published.year}.
           {location}
           Retrieved from the Publications Office of the European Union ({NOTICE_RESOURCE.format(cellar=cellar_name(reference))}).
           The LOTL itself ({LOTL_URL}) names this notice as the latest relevant publication.
Terms:     © European Union. Reuse of the Commission's documents is authorized, provided the source is acknowledged, under
           Commission Decision 2011/833/EU of 12 December 2011 on the reuse of Commission documents (OJ L 330, 14.12.2011, p. 39).
           The Commission accepts no responsibility or liability for the content of the Member States' trusted lists.
Modified:  The digests are copied from section 1 of the notice ("SHA-256 digest (hexadecimal) value"), with the spaces between bytes
           removed and in lowercase. Each was checked against the SHA-256 of the PEM certificate the notice's annex gives for it.
           Nothing else of the notice is included.

The repository's tests also carry a copy of the list of trusted lists as the Commission published it (sequence number {sequence}), unchanged,
to check that these digests verify it. It is not part of this package.
"""


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--root", type=Path, default=Path("."), help="the repository root")
    parser.add_argument("--write", action="store_true", help="record a new notice instead of only reporting it")
    parser.add_argument("--lotl", type=Path, help="read the LOTL from this file instead of fetching it")
    parser.add_argument("--notice", type=Path, help="read the notice (XHTML) from this file instead of fetching it")
    args = parser.parse_args()
    root = args.root.resolve()

    try:
        lotl_bytes = args.lotl.read_bytes() if args.lotl else fetch(LOTL_URL, "application/vnd.etsi.tsl+xml, application/xml")
        lotl = read_lotl(lotl_bytes)
        package = read_package(root)
        print(f"LOTL sequence {lotl['sequence']}: latest notice {lotl['notice']}, signer {lotl['signer']}, later pivots {lotl['pivots'] or 'none'}")
        print(f"Package: notice {package['notice']}, {len(package['digests'])} digests")

        if lotl["pivots"]:
            raise NeedsAPerson(
                f"the LOTL lists pivot LOTLs issued after notice {lotl['notice']} ({', '.join(lotl['pivots'])}): the signing certificates "
                "may have changed without a new notice. Check them against the pivot explanation (#816) before changing the package.")

        if lotl["notice"] == package["notice"]:
            if lotl["signer"] not in package["digests"]:
                raise NeedsAPerson(f"the LOTL is signed by a certificate whose SHA-256 ({lotl['signer']}) is not in notice {package['notice']}")
            print("Up to date.")
            return 0

        cellar = cellar_name(lotl["notice"])
        xhtml = args.notice.read_bytes() if args.notice else fetch(NOTICE_RESOURCE.format(cellar=cellar), "application/xhtml+xml")
        notice = read_notice(xhtml, lotl["notice"])
        if lotl["signer"] not in notice["digests"]:
            raise NeedsAPerson(f"the LOTL's signer ({lotl['signer']}) is not among the digests of notice {lotl['notice']} either")
        print(f"New notice {lotl['notice']} of {notice['published']}: {notice['digests']}")
        if not args.write:
            return 1

        (root / NOTICE_SOURCE).write_text(render_source(lotl["notice"], lotl["location"], notice), encoding="utf-8")
        (root / NOTICES).write_text(render_notices(lotl["notice"], lotl["location"], notice, lotl["sequence"]), encoding="utf-8")
        version = f"{notice['published'].year}.{notice['published'].month}.{notice['published'].day}"
        project = (root / PROJECT).read_text(encoding="utf-8")
        project, count = re.subn(r"<EuLotlAnchorsVersion>[^<]*</EuLotlAnchorsVersion>", f"<EuLotlAnchorsVersion>{version}</EuLotlAnchorsVersion>", project)
        if count != 1:
            raise NeedsAPerson(f"{PROJECT} has no single <EuLotlAnchorsVersion> element")
        (root / PROJECT).write_text(project, encoding="utf-8")
        (root / RECORDED_LOTL).write_bytes(lotl_bytes)
        print(f"Recorded notice {lotl['notice']} as version {version}.")
        return 0
    except NeedsAPerson as problem:
        print(f"::error title=EU LOTL anchors::{problem}")
        return 2
    except (OSError, ET.ParseError, ValueError, UnicodeDecodeError) as problem:
        print(f"::error title=EU LOTL anchors::could not read a source: {problem}")
        return 2


if __name__ == "__main__":
    sys.exit(main())
