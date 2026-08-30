#!/usr/bin/env python3
"""Mutation testing for LSCore's pure-logic units.

Mutation testing asks the only question that matters about a test suite: if the code were wrong,
would anything fail? Line coverage cannot answer it -- most of this codebase is DTOs and generic
plumbing that coverage rewards without a single meaningful assertion.

Why this and not Stryker.NET
----------------------------
Stryker is the tool for this job and its configuration is checked in as stryker-config.json, but
it cannot drive this suite today. Stryker runs tests through VSTest and does not support
Microsoft.Testing.Platform (stryker-mutator/stryker-net#3094), which is the runner every project
here uses. Forced onto a VSTest shim it runs but misattributes kills: three identical runs over
the same twelve mutants reported 33.3%, 33.3% and 8.3% with three different survivor sets, and a
mutant that thirteen tests demonstrably fail on came back as surviving. A wrong mutation score is
worse than none, so the number this repository quotes comes from here instead.

What it does
------------
For every mutant in mutants.json: replace one exact piece of source text, build, run the test
projects that are supposed to notice, restore the file. A mutant is killed if those tests fail and
survives if they pass. A survivor is either a missing test or dead code -- it is never nothing.

Usage
-----
    python3 tests/mutation/run-mutation-tests.py                 # every mutant
    python3 tests/mutation/run-mutation-tests.py --unit Pagination
    python3 tests/mutation/run-mutation-tests.py --break-at 80   # non-zero exit below the score

The source tree is edited in place and restored in a finally block, including on Ctrl-C, so never
run this over a dirty working tree -- it refuses to start on one.
"""

import argparse
import json
import pathlib
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]
CATALOGUE = pathlib.Path(__file__).resolve().parent / "mutants.json"

KILLED, SURVIVED, COMPILE_ERROR = "killed", "survived", "compile error"
EQUIVALENT = "equivalent (expected)"
EQUIVALENT_BUT_KILLED = "equivalent, but killed"


def run(command, **kwargs):
    return subprocess.run(command, cwd=ROOT, capture_output=True, text=True, **kwargs)


def working_tree_is_clean():
    return run(["git", "status", "--porcelain", "src"]).stdout.strip() == ""


def build_and_test(test_projects):
    """Returns KILLED if any of the test projects failed to build or failed a test."""
    for project in test_projects:
        if run(["dotnet", "build", project, "-c", "Release"]).returncode != 0:
            return COMPILE_ERROR

    for project in test_projects:
        if run(["dotnet", "test", project, "-c", "Release", "--no-build"]).returncode != 0:
            return KILLED

    return SURVIVED


def apply_mutant(path, find, replace):
    source = path.read_text()
    occurrences = source.count(find)

    if occurrences != 1:
        raise SystemExit(
            f"{path.relative_to(ROOT)}: the text to mutate appears {occurrences} times, expected "
            f"exactly one. The catalogue is out of date with the source.\n  {find!r}"
        )

    path.write_text(source.replace(find, replace))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unit", help="only units whose name contains this substring")
    parser.add_argument(
        "--break-at",
        type=float,
        default=0.0,
        help="exit non-zero if the mutation score falls below this percentage",
    )
    arguments = parser.parse_args()

    if not working_tree_is_clean():
        raise SystemExit(
            "src/ has uncommitted changes. This script edits the source tree in place; commit or "
            "stash first so a failed restore cannot lose work."
        )

    catalogue = json.loads(CATALOGUE.read_text())["mutants"]
    if arguments.unit:
        catalogue = [u for u in catalogue if arguments.unit.lower() in u["unit"].lower()]
        if not catalogue:
            raise SystemExit(f"No unit matches {arguments.unit!r}.")

    results = []
    started = time.monotonic()

    for unit in catalogue:
        path = ROOT / unit["file"]
        original = path.read_text()

        for case in unit["cases"]:
            print(f"  {case['id']} ... ", end="", flush=True)
            try:
                apply_mutant(path, case["find"], case["replace"])
                status = build_and_test(unit["tests"])
            finally:
                path.write_text(original)

            # A mutant marked equivalent is still run. If the code changes so that it becomes
            # observable, the run says so rather than quietly keeping it out of the score.
            if case.get("equivalent"):
                status = EQUIVALENT if status == SURVIVED else EQUIVALENT_BUT_KILLED

            print(status)
            results.append((unit["unit"], case["id"], status))

    report(results, time.monotonic() - started, arguments.break_at)


def report(results, elapsed, break_at):
    # Equivalent mutants are excluded from the denominator. Each one carries a written
    # justification in mutants.json for why no input can observe it; a mutant is not allowed in
    # there because it was merely hard to kill.
    scored = [r for r in results if r[2] in (KILLED, SURVIVED)]
    killed = [r for r in scored if r[2] == KILLED]
    survivors = [r for r in scored if r[2] == SURVIVED]
    equivalent = [r for r in results if r[2] == EQUIVALENT]
    mislabelled = [r for r in results if r[2] == EQUIVALENT_BUT_KILLED]
    score = 100.0 * len(killed) / len(scored) if scored else 0.0

    print()
    for unit in dict.fromkeys(unit for unit, _, _ in results):
        rows = [r for r in results if r[0] == unit and r[2] in (KILLED, SURVIVED)]
        unit_killed = sum(1 for r in rows if r[2] == KILLED)
        percent = 100.0 * unit_killed / len(rows) if rows else 0.0
        print(f"{percent:6.1f}%  {unit_killed:>2}/{len(rows):<2}  {unit}")

    print(f"\n{len(killed)}/{len(scored)} mutants killed -- mutation score {score:.1f}%")
    if equivalent:
        print(f"{len(equivalent)} equivalent mutants excluded from the score")
    print(f"Elapsed {elapsed / 60:.1f} minutes")

    if mislabelled:
        print("\nMarked equivalent in the catalogue but killed -- the justification is stale:")
        for unit, mutant, _ in mislabelled:
            print(f"  {unit}: {mutant}")

    if survivors:
        print("\nSurvivors (each is a missing test or dead code):")
        for unit, mutant, _ in survivors:
            print(f"  {unit}: {mutant}")

    compile_errors = [r for r in results if r[2] == COMPILE_ERROR]
    if compile_errors:
        print("\nDid not compile, so not counted:")
        for unit, mutant, _ in compile_errors:
            print(f"  {unit}: {mutant}")

    if score < break_at or mislabelled:
        if score < break_at:
            print(f"\nBelow the {break_at:.1f}% threshold.")
        sys.exit(1)


if __name__ == "__main__":
    main()
