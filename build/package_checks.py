"""Validate the package contract using evaluated MSBuild and the actual NuGet archives."""
import hashlib
import json
from pathlib import Path
import re
import struct
import subprocess
import xml.etree.ElementTree as ET
import zipfile

from markdown_it import MarkdownIt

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


def ignore_coverage(root):
    probes = [".vs/state", ".idea/workspace.xml", "src/App.user", "settings.suo", "project.userprefs", "TestResults/a.trx",
              "build.log", "build.cache", "src/App/Properties/launchSettings.json", "a.nupkg", "a.snupkg"]
    result = set(output("git", "-c", "core.excludesFile=", "check-ignore", "--no-index", *probes, cwd=root).splitlines())
    require(set(probes) == result, "Missing ignore coverage: " + str(set(probes) - result))


def check_release_readme(text, source, *, require_install=False):
    # Ignore wrapping and Markdown quote prefixes when identifying the release notice.
    prose = " ".join(re.sub(r"(?m)^ {0,3}>[ \t]?", "", text).casefold().split())
    require("the nuget package is not available at this time." not in prose,
            f"{source} contains the unreleased admonition")
    require("img.shields.io/badge/status-unreleased-yellow" not in prose and "![status: unreleased]" not in prose,
            f"{source} contains the unreleased badge")

    tokens = MarkdownIt("commonmark").parse(text)
    install = False
    for index, token in enumerate(tokens):
        if token.type == "heading_open":
            heading = tokens[index + 1].content.strip()
            require(heading.casefold() != "installation (coming soon)", f"{source} contains the coming-soon heading")
            if token.level == 0 and token.tag == "h2" and heading == "Install":
                install = True
    require(not require_install or install, f"{source} needs the Install heading")


def inspect_archives(directory, props, sha, release=False):
    version = props["PackageVersion"]
    prefix = PACKAGE + "." + version
    require({p.name for p in directory.iterdir()} == {prefix + ext for ext in (".nupkg", ".snupkg")}, "Unexpected archive set")
    icon = ROOT / "icon.png"
    require(props["PackageIcon"] == ("icon.png" if icon.is_file() else ""), "Icon metadata differs from source")
    for ext in (".nupkg", ".snupkg"):
        path = directory / (prefix + ext)
        with zipfile.ZipFile(path) as z:
            names = z.namelist()
            require(len(names) == len(set(names)), "Duplicate archive entries")
            core = "package/services/metadata/core-properties/nuget.psmdcp"
            metadata = {PACKAGE + ".nuspec", "_rels/.rels", "[Content_Types].xml", core}
            require(metadata <= set(names), "Missing package metadata")
            expected = {f"lib/{tfm}/{PACKAGE}.pdb" for tfm in TFMS}
            if ext == ".nupkg":
                docs = {"README.md": ROOT / "src" / PACKAGE / "README.md",
                        **{n: ROOT / n for n in ("LICENSE", "SECURITY.md", "PRIVACY.md", "THIRD-PARTY-NOTICES.md")}}
                expected = set(docs) | {f"lib/{tfm}/{PACKAGE}.{suffix}" for tfm in TFMS for suffix in ("dll", "xml")}
                if icon.is_file():
                    expected.add("icon.png")
            difference = set(names) ^ (expected | metadata)
            require(not difference, f"Unexpected {ext} payload: {sorted(difference)}")
            nuspec = ET.fromstring(z.read(PACKAGE + ".nuspec")).find("{*}metadata")
            identity = {"id": PACKAGE, "version": version, "projectUrl": URL}
            if ext == ".nupkg":
                identity.update(authors="KeelMatrix", license="MIT", readme="README.md")
            else:
                symbol_type = nuspec.find("{*}packageTypes/{*}packageType")
                require(symbol_type is not None and symbol_type.get("name") == "SymbolsPackage", "Wrong symbol package type")
            for key, value in identity.items():
                require(nuspec.findtext("{*}" + key) == value, "Incorrect " + key + " in " + ext)
            repo = nuspec.find("{*}repository")
            require(repo is not None and repo.get("url") == URL and repo.get("type") == "git" and repo.get("commit") == sha,
                    "Repository metadata differs from candidate")
            require(nuspec.findtext("{*}tags").split() == props["PackageTags"].split(";"), "Nuspec tags differ")
            dependencies = nuspec.findall("{*}dependencies")
            require(len(dependencies) == 1, "Expected one dependency section")
            namespace = nuspec.tag[:nuspec.tag.index("}") + 1]
            groups = list(dependencies[0])
            require(sorted(g.get("targetFramework", "") for g in groups) == [".NETStandard2.0", "net8.0"]
                    and all(g.tag == namespace + "group" for g in groups),
                    "Unexpected dependency groups")
            for group in groups:
                framework = group.get("targetFramework")
                expected_deps = [("KeelMatrix.Telemetry", "0.1.1"), ("SharpZipLib", "1.4.2")]
                if framework == ".NETStandard2.0":
                    expected_deps.append(("System.Text.Json", "10.0.16"))
                require(sorted((d.get("id", ""), d.get("version", "")) for d in group) == expected_deps
                        and all(d.tag == namespace + "dependency" for d in group),
                        f"Unexpected direct dependencies for {framework} in {ext}")
            relationships = ET.fromstring(z.read("_rels/.rels"))
            core_type = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties"
            require([r.get("Target") for r in relationships if r.get("Type") == core_type] == ["/" + core],
                    "Incorrect core-properties relationship")
            require(ET.fromstring(z.read(core)).tag == "{http://schemas.openxmlformats.org/package/2006/metadata/core-properties}coreProperties",
                    "Invalid core-properties part")
            if ext == ".nupkg":
                if release:
                    check_release_readme(z.read("README.md").decode("utf-8-sig"), f"{path.name}/README.md")
                    require(icon.is_file(), "Release package requires icon.png")
                for name, source in docs.items():
                    require(z.read(name) == source.read_bytes(), f"Packed {name} differs")
                if icon.is_file():
                    data = z.read("icon.png")
                    require(data == icon.read_bytes() and len(data) <= 200 * 1024 and data[:8] == b"\x89PNG\r\n\x1a\n"
                            and data[12:16] == b"IHDR" and struct.unpack(">II", data[16:24]) == (512, 512), "Invalid package icon")
                require(nuspec.findtext("{*}icon") == ("icon.png" if icon.is_file() else None), "Wrong package icon entry")
            else:
                for name in expected:
                    data = z.read(name)
                    require(data.startswith(b"BSJB") and sha.encode() in data and b"raw.githubusercontent.com/KeelMatrix/RData" in data,
                            "Portable symbols must link to this revision")
        print(path.name, hashlib.sha256(path.read_bytes()).hexdigest(), flush=True)

    result = subprocess.run(["dotnet", "run", "--file", str(ROOT / "build" / "CheckSymbols.cs"), "--",
                    str(directory / (prefix + ".nupkg")), str(directory / (prefix + ".snupkg")), *TFMS],
                    cwd=ROOT, capture_output=True, text=True)
    require(result.returncode == 0, "Symbol inspection failed: " + result.stdout + result.stderr)
