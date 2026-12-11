"""Verify inventory and identity checks against real SDK-built archives."""
from contextlib import redirect_stdout
from copy import deepcopy
from io import StringIO
from pathlib import Path
import shutil
import tempfile
import warnings
from xml.etree import ElementTree as ET
from zipfile import ZipFile

from package_checks import PACKAGE, TFMS, inspect_archives
from test_package_checks import UNRELEASED_MARKERS


def archive_regressions(feed, props, sha):
    prefix = PACKAGE + "." + props["PackageVersion"]
    core = "package/services/metadata/core-properties/nuget.psmdcp"
    with tempfile.TemporaryDirectory(prefix="rdata-archive-") as scratch:
        directory = Path(scratch)
        for source in feed.iterdir():
            shutil.copyfile(source, directory / source.name)

        def reject(ext, transform, reason, *, release=False):
            file = prefix + ext
            with ZipFile(feed / file) as source:
                entries = [(name, source.read(name)) for name in source.namelist()]
            with ZipFile(directory / file, "w") as target, warnings.catch_warnings():
                warnings.filterwarnings("ignore", message="Duplicate name:", category=UserWarning)
                for name, data in transform(entries):
                    target.writestr(name, data)
            try:
                with redirect_stdout(StringIO()):
                    inspect_archives(directory, props, sha, release=release)
            except ValueError as failure:
                if reason not in str(failure):
                    raise AssertionError(f"Unexpected rejection: {failure}") from failure
            else:
                raise AssertionError(f"Accepted incorrect {ext} archive: {reason}")
            finally:
                shutil.copyfile(feed / file, directory / file)

        for ext in (".nupkg", ".snupkg"):
            for extra in ("notes.txt", core.rsplit("/", 1)[0] + "/extra.txt", core.rsplit("/", 1)[0] + "/sub/extra.txt"):
                reject(ext, lambda entries: entries + [(extra, b"sample")], "payload")
            for part in (core, "_rels/.rels", "[Content_Types].xml"):
                reject(ext, lambda entries: [(n, d) for n, d in entries if n != part], "Missing package metadata")
                reject(ext, lambda entries: entries + [(part, dict(entries)[part])], "Duplicate archive entries")
            asset = f"lib/{TFMS[0]}/{PACKAGE}." + ("dll" if ext == ".nupkg" else "pdb")
            reject(ext, lambda entries: [(n, d) for n, d in entries if n != asset], "payload")
            reject(ext, lambda entries: entries + [(asset, dict(entries)[asset])], "Duplicate archive entries")
            reject(ext, lambda entries: [(n, d.replace(b"nuget.psmdcp", b"example.psmdcp") if n == "_rels/.rels" else d)
                                         for n, d in entries], "core-properties relationship")
            for repeat_group in (False, True):
                def duplicate_dependency(entries):
                    for name, data in entries:
                        if name.endswith(".nuspec"):
                            root = ET.fromstring(data)
                            deps = root.find("{*}metadata/{*}dependencies")
                            parent = deps if repeat_group else deps[0]
                            parent.append(deepcopy(parent[0]))
                            data = ET.tostring(root)
                        yield name, data
                reject(ext, duplicate_dependency, "dependency groups" if repeat_group else "direct dependencies")

        for reason, marker in UNRELEASED_MARKERS.items():
            def marked_readme(entries):
                for name, data in entries:
                    yield name, marker.encode("utf-8") if name == "README.md" else data
            reject(".nupkg", marked_readme, reason, release=True)

        paths = [f"lib/{tfm}/{PACKAGE}.pdb" for tfm in TFMS]
        for indices in ((1, 0), (0, 0), (1, 1)):
            def substitute_symbols(entries):
                original = dict(entries)
                for name, data in entries:
                    if name in paths:
                        data = original[paths[indices[paths.index(name)]]]
                    yield name, data
            reject(".snupkg", substitute_symbols, "Portable PDB does not match")
    print("Archive controls passed for both package types, all three release README markers and all three mismatched symbol pairs.", flush=True)
