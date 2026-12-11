"""Run from a checkout with Python 3.10+, git, the pinned SDK and .NET 10/11 runtimes."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys

from consumer import smoke
from test_archives import archive_regressions
from changelog import check_tag
from package_checks import ROOT, PACKAGE, check_release_readme, ignore_coverage, inspect_archives, output, project_metadata, require


def run(*command):
    print("+", *command, flush=True)
    subprocess.run(command, cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser(description="Release checks require document-level headings in the target entry. "
                                     "The first release needs a bullet with visible note text under Added. "
                                     "Checkboxes count only when the item contains visible note text beyond the marker "
                                     "and any HTML comments.")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--release-tag", help="verify the tag at HEAD, finalized changelog, root and packed READMEs, and release package")
    mode.add_argument("--pre-tag", help="verify the finalized changelog, root and packed READMEs, and release package before tagging")
    mode.add_argument("--inspect-packages", type=Path)
    args = parser.parse_args()
    os.environ.update(KEELMATRIX_NO_TELEMETRY="1", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    sha = output("git", "rev-parse", "HEAD")
    props = project_metadata()
    if args.inspect_packages is not None:
        inspect_archives(args.inspect_packages.resolve(), props, sha)
        return
    tag = args.release_tag if args.release_tag is not None else args.pre_tag
    if tag is not None:
        check_tag(tag, props["PackageVersion"], (ROOT / "CHANGELOG.md").read_text(encoding="utf-8-sig"))
        readme = subprocess.check_output(["git", "show", f"{sha}:README.md"], cwd=ROOT)
        check_release_readme(readme.decode("utf-8-sig"), "Committed README.md", require_install=True)
        require(subprocess.run(["git", "diff", "--quiet", sha, "--", "README.md", "CHANGELOG.md"], cwd=ROOT).returncode == 0,
                "Commit the finalized root README and changelog before release validation")
    if args.release_tag:
        require(output("git", "rev-list", "-n", "1", args.release_tag) == sha, "Release tag does not point to HEAD")
    ignore_coverage(ROOT)
    run(sys.executable, str(ROOT / "build" / "test_package_checks.py"))
    run("dotnet", "restore", "--locked-mode", "--configfile", "NuGet.config")
    run("dotnet", "format", "--verify-no-changes", "--no-restore")
    run("dotnet", "build", "-c", "Release", "--no-restore")
    run("dotnet", "test", "tests/KeelMatrix.RData.Tests", "-c", "Release", "--no-build", "--no-restore")
    audit = json.loads(output("dotnet", "package", "list", "--vulnerable", "--include-transitive", "--format", "json", "--no-restore"))
    require(not audit.get("problems") and not any(p.get("vulnerabilities") for project in audit["projects"]
            for framework in project.get("frameworks", []) for group in ("topLevelPackages", "transitivePackages")
            for p in framework.get(group, [])), "NuGet reported a vulnerability or audit problem")
    feed = ROOT / "artifacts" / "packages"
    feed.mkdir(parents=True, exist_ok=True)
    run("dotnet", "pack", "src/" + PACKAGE, "-c", "Release", "--no-build", "--no-restore", "-o", str(feed))
    inspect_archives(feed, props, sha, tag is not None)
    archive_regressions(feed, props, sha)
    smoke(feed, props["PackageVersion"], sha)


if __name__ == "__main__":
    main()
