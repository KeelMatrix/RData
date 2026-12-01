"""Run from a checkout with Python 3.10+, git, the pinned SDK and .NET 10/11 runtimes."""
import argparse
import json
import os
import subprocess
import sys

from consumer import smoke
from package_checks import ROOT, PACKAGE, check_tag, ignore_coverage, inspect_archives, output, project_metadata, require


def run(*command):
    print("+", *command, flush=True)
    subprocess.run(command, cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--release-tag")
    args = parser.parse_args()
    os.environ.update(KEELMATRIX_NO_TELEMETRY="1", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    sha = output("git", "rev-parse", "HEAD")
    props = project_metadata()
    if args.release_tag:
        check_tag(args.release_tag, props["PackageVersion"], (ROOT / "CHANGELOG.md").read_text())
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
    inspect_archives(feed, props, sha, bool(args.release_tag))
    smoke(feed, props["PackageVersion"], sha)


if __name__ == "__main__":
    main()
