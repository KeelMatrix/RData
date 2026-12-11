import copy
from pathlib import Path
import subprocess
import tempfile
import unittest
from changelog import check_tag
from package_checks import PACKAGE, URL, ROOT, check_release_readme, graph, ignore_coverage, unique_object


UNRELEASED_MARKERS = {
    "admonition": ("> [!IMPORTANT]\n> This project is currently under active development and has not yet\n"
                   "> been released. The NuGet package is not available at this time.\n"
                   "> Installation instructions are provided in anticipation of the first\n> public release."),
    "badge": "![Status: Unreleased](https://img.shields.io/badge/Status-Unreleased-yellow)",
    "coming-soon heading": "## Installation (Coming Soon)",
}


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
        for tag, text in (("", notes), ("v0.1.1", notes), ("v0.1.0", "## [Unreleased]"),
                          ("v0.1.0", "## [Unreleased]\n" + notes), ("v0.1.0", notes.replace("01-01", "13-01")),
                          ("v0.1.0-pre", notes), ("v0.1.0", notes.replace("Read vectors.", "TBD"))):
            with self.assertRaises(ValueError):
                check_tag(tag, "0.1.0", text)

    def test_finalized_root_readme(self):
        final = "# RData\n\n> [!IMPORTANT]\n> Use supported files.\n\n## Install\n"
        check_release_readme(final, "root", require_install=True)
        for reason, marker in UNRELEASED_MARKERS.items():
            with self.subTest(reason=reason), self.assertRaisesRegex(ValueError, reason):
                check_release_readme(final + "\n" + marker, "root", require_install=True)
        for missing in ("", "### Install", "> ## Install", "```md\n## Install\n```"):
            with self.subTest(missing=missing), self.assertRaisesRegex(ValueError, "Install heading"):
                check_release_readme(missing, "root", require_install=True)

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

    def test_visible_release_headings(self):
        draft = "## [Unreleased]\n\n"
        final = "## [0.1.0] - 2026-01-01\n### Added\n- Read data.\n"
        planned = "### [0.1.0] - Planned"
        for title in ("`v0.1.0`", "**[0.1.0]**", "_Version_ **v0.1.0**",
                      "[**v0.1.0**](somewhere)", "v0.<!--internal-->1.0", "~~v0.1.0~~"):
            for heading in ("### " + title + " - Planned", title + " - Planned\n==="):
                for text in (draft + heading + "\n\n" + final,
                             final + "\n## [0.0.1] - 2025-12-01\n" + heading):
                    with self.subTest(heading=heading, text=text), self.assertRaises(ValueError):
                        check_tag("v0.1.0", "0.1.0", text)
        for prefix in ("<!--\n" + planned + "\n-->\n", "```md\n<!--\n" + planned + "\n```\n",
                       "<!--\n~~~\n" + planned + "\n-->\n", "### **[0.1.10]** - Planned\n"):
            with self.subTest(prefix=prefix):
                check_tag("v0.1.0", "0.1.0", draft + prefix + final)
        check_tag("v0.1.0", "0.1.0", draft + final + "\n[0.1.0]: release\n[Unreleased]: changes\n")
        for hidden in ("<!--\n" + final + "-->", "~~~markdown\n" + final + "~~~",
                       "    " + final.strip().replace("\n", "\n    "),
                       final.replace("### Added", "<!--\n### Added\n-->"),
                       "<details>\n\n" + final + "\n</details>"):
            with self.subTest(hidden=hidden), self.assertRaises(ValueError):
                check_tag("v0.1.0", "0.1.0", draft + hidden)

    def test_added_needs_visible_text_in_its_own_list(self):
        section = "## [0.1.0] - 2026-01-01\n### Added\n\n"
        for body in ("<!--\n- Hidden.\n-->", "- <!-- Hidden. -->", "- <!-- Hidden\n  text. -->",
                     "- &nbsp;", "- \u200b", "- [](/url)", "Read data.", "```\n- Example.\n```",
                     "-\n  ```\n  Example.\n  ```", "- <span hidden>Read.</span>",
                     "> - Example.", "## [0.0.1] - 2025-01-01\n### Added\n- Older.",
                     "# Appendix\n- Elsewhere.", "Added elsewhere\n---\n- Elsewhere."):
            with self.subTest(body=body), self.assertRaises(ValueError):
                check_tag("v0.1.0", "0.1.0", section + body)
        for body in ("- Read <!-- planned -->data.", "- **Read** [data](here).",
                     "- <!-- hidden -->Visible.", "- <!-- hidden -->\n- Read `RDS`.",
                     "* Read data.", "+ Read data.", "-\n  Read data.",
                     "- Read data.\n\n<!--\n### Fixed\n- Previously planned.\n-->"):
            with self.subTest(body=body):
                check_tag("v0.1.0", "0.1.0", section + body)

    def test_task_list_controls_need_visible_note_text(self):
        section = "## [0.1.0] - 2026-01-01\n### Added\n\n"
        older = "\n\n## [0.0.1] - 2025-01-01\n### Added\n- Older note."
        for body in ("- [ ] <!-- hidden -->", "- [x] <!-- hidden -->",
                     "- [X] <!-- hidden -->\n\n  ~~~markdown\n  Example.\n  ~~~",
                     "- [ ] <!-- hidden -->\n  - [x] <!-- hidden -->", "- [ ] <!-- hidden -->" + older,
                     "- [x]"):
            with self.subTest(body=body), self.assertRaisesRegex(ValueError, "visible release note"):
                check_tag("v0.1.0", "0.1.0", section + body)
        for body in ("- [ ] Reads vectors.", "- [x] <!-- hidden --> Reads vectors.", "- [X] **Reads vectors.**",
                     "- [ ] <!-- hidden -->\n- Reads vectors.", "- [ ]\n  - [x] Reads vectors.",
                     "- Reads literal `[x]` values.", "- `[x]`", r"- \[x\]", "- [x](reference)"):
            with self.subTest(body=body):
                check_tag("v0.1.0", "0.1.0", section + body)

    def test_headings_cannot_change_release_or_category_inside_a_list(self):
        section = "## [0.1.0] - 2026-01-01\n### Added\n\n"
        for heading in ("# Appendix", "## [0.0.1] - 2025-01-01", "### **Changed**", "### Added",
                        "#### Details", "Removed\n  ---"):
            for body in ("- " + heading, "- " + heading + "\n\n  - Older note.",
                         "- Read data.\n\n  " + heading,
                         "- Read data.\n  1. " + heading.replace("\n  ", "\n     ")):
                with self.subTest(body=body), self.assertRaisesRegex(ValueError, "heading"):
                    check_tag("v0.1.0", "0.1.0", section + body)
        for body in ("- Read data.\n\n1. ### Changed", "- Read data.\n\n> ### Removed"):
            with self.subTest(body=body), self.assertRaisesRegex(ValueError, "heading"):
                check_tag("v0.1.0", "0.1.0", section + body)
        for body in ("- Read data.\n  - Includes dimensions.", "- Read data.\n\n  1. Nested detail.",
                     "- Read data.\n\n  ~~~markdown\n  ### Removed\n  ~~~",
                     "- Read data.\n\n  <!--\n  ## [0.0.1] - 2025-01-01\n  -->",
                     "- Read data.\n\n## [0.0.1] - 2025-01-01\n### Fixed\n- Older note."):
            with self.subTest(body=body):
                check_tag("v0.1.0", "0.1.0", section + body)
        later = "## [0.1.1] - 2026-01-02\n### Fixed\n"
        check_tag("v0.1.1", "0.1.1", later + "- Corrected labels.\n" + section + "- Read data.")
        with self.assertRaisesRegex(ValueError, "heading"):
            check_tag("v0.1.1", "0.1.1", later + "- ## [0.1.0] - 2026-01-01\n  - Older note.")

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
