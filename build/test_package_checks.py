import copy
from pathlib import Path
import subprocess
import tempfile
import unittest
from package_checks import PACKAGE, URL, ROOT, check_tag, graph, ignore_coverage, unique_object


class MetadataTests(unittest.TestCase):
    def setUp(self):
        self.manifest = {"schemaVersion": 1, "packages": {PACKAGE: {"role": "primary", "visibility": "public-product"}}}
        self.project = {"PackageId": PACKAGE, "PackageProjectUrl": URL, "RepositoryUrl": URL,
                        "PackageTags": "keelmatrix-public-product;keelmatrix-primary;dotnet"}

    def test_graph_controls(self):
        graph(self.manifest, [self.project])
        for field, value in (("RepositoryUrl", URL + "/old"), ("PackageProjectUrl", URL + "/old"),
                             ("PackageTags", "keelmatrix-primary"), ("PackageTags", self.project["PackageTags"] + ";keelmatrix-primary"),
                             ("PackageTags", "keelmatrix-internal-package;keelmatrix-primary"),
                             ("PackageTags", self.project["PackageTags"] + ";keelmatrix-component")):
            with self.subTest(field=field, value=value), self.assertRaises(ValueError):
                graph(self.manifest, [dict(self.project, **{field: value})])
        with self.assertRaises(ValueError):
            graph(self.manifest, [])
        second = dict(self.project, PackageId="Extra")
        with self.assertRaises(ValueError):
            graph(self.manifest, [self.project, second])
        with self.assertRaises(ValueError):
            graph(dict(self.manifest, packages={}), [self.project])
        other = copy.deepcopy(self.manifest)
        other["packages"]["Extra"] = other["packages"][PACKAGE]
        with self.assertRaises(ValueError):
            graph(other, [self.project, second])
        with self.assertRaises(ValueError):
            graph(dict(self.manifest, packages={PACKAGE: {"role": "component", "visibility": "public-product"}}),
                  [dict(self.project, PackageTags="keelmatrix-public-product;keelmatrix-component")])
        with self.assertRaises(ValueError):
            unique_object([("role", "primary"), ("role", "component")])

    def test_release_state(self):
        notes = "## [Unreleased]\n\n## [0.1.0] - 2026-01-01\n\n### Added\n\n- Read vectors.\n"
        check_tag("v0.1.0", "0.1.0", notes)
        for tag, text in (("v0.1.1", notes), ("v0.1.0", "## [Unreleased]"), ("v0.1.0", notes.replace("01-01", "13-01")),
                          ("v0.1.0-pre", notes), ("v0.1.0", notes.replace("Read vectors.", "TBD"))):
            with self.assertRaises(ValueError):
                check_tag(tag, "0.1.0", text)

    def test_first_release_notes(self):
        tag, version = "v0.1.0", "0.1.0"
        heading = "## [0.1.0] - 2026-01-01"
        notes = heading + "\n\n### Added\n\n- Read vectors.\n"
        for marker in ("not yet published", "unreleased", "planned", "TBD", "not yet released", "now",
                       "no longer", "previously", "formerly", "used to", "fixed", "fixes", "corrected",
                       "resolved", "addressed", "this removes", "this fixes", "changed from"):
            with self.subTest(marker=marker), self.assertRaises(ValueError):
                check_tag(tag, version, notes.replace("Read vectors.", marker.upper() + " read vectors."))
        for bad in (notes.replace("### Added", "### Fixed"), notes.replace("### Added", ""),
                    notes + "\n### Changed\n- Other.\n", notes + "\n" + heading,
                    notes + "\n## [0.1.0] - Planned", notes + "\n## [0.1.0]",
                    notes.replace("2026-01-01", "9999-01-01"), notes.replace("- Read vectors.", "")):
            with self.subTest(text=bad), self.assertRaises(ValueError):
                check_tag(tag, version, bad)
        check_tag("v0.1.1", "0.1.1", "## [0.1.1] - 2026-01-02\n### Fixed\n- Corrected labels.\n" + notes)

    def test_target_release_has_one_heading_in_the_whole_changelog(self):
        final = "## [0.1.0] - 2026-01-01\n### Added\n- Read vectors.\n"
        for depth in range(1, 7):
            for title in ("[0.1.0] - Planned", "0.1.0 - pending", "v0.1.0", "[0.1.0] - 2026-01-01"):
                heading = "  " + "#" * depth + " " + title + "\n"
                for notes in ("## [Unreleased]\n" + heading + final,
                              final + "## [0.0.1] - 2025-12-01\n" + heading):
                    with self.subTest(notes=notes), self.assertRaises(ValueError):
                        check_tag("v0.1.0", "0.1.0", notes)
        check_tag("v0.1.0", "0.1.0", "## [Unreleased]\n### [0.1.1] - Planned\n"
                  "#### 0.1.10\n- Compare against 0.1.0.\n" + final)
        for heading in ("[0.1.0] - Planned\n---\n", "### Version v0.1.0 - Planned\n", "### Release 0.1.0: Planned\n",
                        "#### Planned [0.1.0]\n", "### [0.1.0](release-notes) - Planned\n"):
            with self.subTest(heading=heading), self.assertRaises(ValueError):
                check_tag("v0.1.0", "0.1.0", "## [Unreleased]\n" + heading + final)
        example = "````markdown\n### [0.1.0] - Planned\n```\n````\n"
        check_tag("v0.1.0", "0.1.0", "## [Unreleased]\n" + example + final)
        with self.assertRaises(ValueError):
            check_tag("v0.1.0", "0.1.0", "~~~\n" + final + "~~~\n")

    def test_missing_ide_ignore_fails(self):
        with tempfile.TemporaryDirectory() as scratch:
            root = Path(scratch)
            subprocess.run(["git", "init", "-q"], cwd=root, check=True)
            rules = (ROOT / ".gitignore").read_text()
            (root / ".gitignore").write_text(rules.replace("*.userprefs", ""))
            with self.assertRaises(ValueError):
                ignore_coverage(root)


if __name__ == "__main__":
    unittest.main()
