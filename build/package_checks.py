"""Validate the package contract using evaluated MSBuild and the actual NuGet archives."""
from datetime import date
import hashlib
import json
from pathlib import Path
import re
import struct
import subprocess
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = "KeelMatrix.RData"
URL = "https://github.com/KeelMatrix/RData"
TFMS = ("net8.0", "netstandard2.0")
SENTINELS = {"keelmatrix-public-product", "keelmatrix-internal-package", "keelmatrix-primary", "keelmatrix-component"}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def output(*command, cwd=ROOT):
    return subprocess.check_output(command, cwd=cwd, text=True, encoding="utf-8").strip()


def unique_object(pairs):
    obj = {}
    for key, value in pairs:
        require(key not in obj, f"Duplicate JSON property {key}")
        obj[key] = value
    return obj


def graph(manifest, projects):
    require(set(manifest) == {"schemaVersion", "packages"} and type(manifest["schemaVersion"]) is int
            and manifest["schemaVersion"] == 1, "Invalid website manifest schema")
    entries = manifest["packages"]
    ids = [p["PackageId"] for p in projects]
    require(set(entries) == set(ids) and len(ids) == len(set(ids)), "Manifest and packable projects differ")
    primaries = 0
    for p in projects:
        entry = entries[p["PackageId"]]
        require(set(entry) == {"visibility", "role"}, "Invalid manifest entry")
        vis, role = entry["visibility"], entry["role"]
        require(vis in ("public-product", "internal-package") and role in ("primary", "component"), "Invalid classification")
        tags = [t.lower() for t in re.split(r"[;\s]+", p["PackageTags"]) if t]
        require(sorted(t for t in tags if t in SENTINELS) == sorted(["keelmatrix-" + vis, "keelmatrix-" + role]),
                "Classification differs from package tags")
        require(p["RepositoryUrl"] == p["PackageProjectUrl"] == URL, "Package URL mismatch")
        primaries += int(role == "primary")
    require(primaries == 1 and entries.get(PACKAGE) == {"role": "primary", "visibility": "public-product"},
            "Expected one public primary package")


def project_metadata():
    fields = "IsPackable,PackageId,PackageVersion,PackageTags,PackageProjectUrl,RepositoryUrl,PackageIcon,TargetFrameworks"
    projects = []
    for path in ROOT.rglob("*.csproj"):
        if {"bin", "obj", "artifacts", ".git"}.intersection(path.relative_to(ROOT).parts):
            continue
        props = json.loads(output("dotnet", "msbuild", str(path), "-nologo", "-getProperty:" + fields))["Properties"]
        if props["IsPackable"].lower() == "true":
            projects.append(props)
    manifest = json.loads((ROOT / "keelmatrix.website.json").read_text(), object_pairs_hook=unique_object)
    graph(manifest, projects)
    require(len(projects) == 1 and projects[0]["TargetFrameworks"].split(";") == list(TFMS), "Unexpected shipping graph")
    version = projects[0]["PackageVersion"]
    for readme in (ROOT / "README.md", ROOT / "src" / PACKAGE / "README.md"):
        installs = re.findall(r"^dotnet add package (\S+) --version (\S+)$", readme.read_text(encoding="utf-8"), re.M)
        require(installs == [(PACKAGE, version)], "Install example differs from project version")
    return projects[0]


def check_tag(tag, version, changelog):
    require(re.fullmatch(r"v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)", tag) and tag == "v" + version, "Tag and package version differ")
    headings = re.findall(r"^## \[(\d+\.\d+\.\d+)\] - (\d{4}-\d{2}-\d{2})$", changelog, re.M)
    require(headings and headings[0][0] == version and sum(v == version for v, _ in headings) == 1,
            "Changelog needs a dated entry for this release")
    require(date.fromisoformat(headings[0][1]) <= date.today(), "Future changelog date")
    section = re.split(r"^## ", changelog.split(f"## [{version}] - {headings[0][1]}", 1)[1], maxsplit=1, flags=re.M)[0]
    require(re.search(r"^- \S", section, re.M) and not re.search(r"\b(TBD|planned|unreleased)\b", section, re.I), "Incomplete release notes")


def ignore_coverage(root):
    probes = [".vs/state", ".idea/workspace.xml", "src/App.user", "settings.suo", "project.userprefs", "TestResults/a.trx",
              "build.log", "build.cache", "src/App/Properties/launchSettings.json", "a.nupkg", "a.snupkg"]
    result = set(output("git", "-c", "core.excludesFile=", "check-ignore", "--no-index", *probes, cwd=root).splitlines())
    require(set(probes) == result, "Missing ignore coverage: " + str(set(probes) - result))


def inspect_archives(directory, props, sha, release=False):
    version = props["PackageVersion"]
    prefix = PACKAGE + "." + version
    require({p.name for p in directory.iterdir()} == {prefix + ext for ext in (".nupkg", ".snupkg")}, "Unexpected archive set")
    icon = ROOT / "icon.png"
    require(not release or icon.is_file(), "Release package requires icon.png")
    require(props["PackageIcon"] == ("icon.png" if icon.is_file() else ""), "Icon metadata differs from source")
    for ext in (".nupkg", ".snupkg"):
        path = directory / (prefix + ext)
        with zipfile.ZipFile(path) as z:
            names = z.namelist()
            require(len(names) == len(set(names)), "Duplicate archive entries")
            nuspec = ET.fromstring(z.read(PACKAGE + ".nuspec")).find("{*}metadata")
            identity = {"id": PACKAGE, "version": version, "projectUrl": URL}
            if ext == ".nupkg":
                identity.update(authors="KeelMatrix", license="MIT", readme="README.md")
            else:
                symbol_type = nuspec.find("{*}packageTypes/{*}packageType")
                require(symbol_type is not None and symbol_type.get("name") == "SymbolsPackage", "Wrong symbol package type")
            for key, expected in identity.items():
                require(nuspec.findtext("{*}" + key) == expected, "Incorrect " + key + " in " + ext)
            repo = nuspec.find("{*}repository")
            require(repo is not None and repo.get("url") == URL and repo.get("type") == "git" and repo.get("commit") == sha,
                    "Repository metadata differs from candidate")
            require(nuspec.findtext("{*}tags").split() == props["PackageTags"].split(";"), "Nuspec tags differ")
            groups = nuspec.findall("{*}dependencies/{*}group")
            require({g.get("targetFramework") for g in groups} == {".NETStandard2.0", "net8.0"}, "Missing dependency group")
            for group in groups:
                require({d.get("id"): d.get("version") for d in group} == {"SharpZipLib": "1.4.2", "KeelMatrix.Telemetry": "0.1.1"},
                        "Unexpected direct dependencies")
            payload = {n for n in names if not n.startswith("package/services/metadata/core-properties/") and
                       n not in {PACKAGE + ".nuspec", "_rels/.rels", "[Content_Types].xml"}}
            if ext == ".nupkg":
                docs = {"README.md": ROOT / "src" / PACKAGE / "README.md",
                        **{n: ROOT / n for n in ("LICENSE", "SECURITY.md", "PRIVACY.md", "THIRD-PARTY-NOTICES.md")}}
                for name, source in docs.items():
                    require(z.read(name) == source.read_bytes(), f"Packed {name} differs")
                expected = set(docs) | {f"lib/{tfm}/{PACKAGE}.{s}" for tfm in TFMS for s in ("dll", "xml")}
                if icon.is_file():
                    data = z.read("icon.png")
                    require(data == icon.read_bytes() and len(data) <= 200 * 1024 and data[:8] == b"\x89PNG\r\n\x1a\n"
                            and data[12:16] == b"IHDR" and struct.unpack(">II", data[16:24]) == (512, 512), "Invalid package icon")
                    expected.add("icon.png")
                require(nuspec.findtext("{*}icon") == ("icon.png" if icon.is_file() else None), "Wrong package icon entry")
            else:
                expected = {f"lib/{tfm}/{PACKAGE}.pdb" for tfm in TFMS}
                for name in expected:
                    data = z.read(name)
                    require(data.startswith(b"BSJB") and sha.encode() in data and b"raw.githubusercontent.com/KeelMatrix/RData" in data,
                            "Portable symbols must link to this revision")
            require(payload == expected, f"Unexpected {ext} payload: {payload.symmetric_difference(expected)}")
        print(path.name, hashlib.sha256(path.read_bytes()).hexdigest(), flush=True)
