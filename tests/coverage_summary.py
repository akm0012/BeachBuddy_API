"""Report one suite in CI, or both suites from the same build locally."""

import sys
from pathlib import Path
from xml.etree import ElementTree


def one_file(directory, pattern):
    files = list(directory.glob(pattern))
    if len(files) != 1:
        raise SystemExit(f"Expected one {pattern} under {directory}. Use a fresh results directory.")
    return files[0]


def summarize(directory):
    trx = ElementTree.parse(one_file(directory, "*.trx"))
    counts = trx.find(".//{*}Counters").attrib
    print(f"## {directory.name.capitalize()} tests")
    print(f"{counts['passed']} passed, {counts['failed']} failed, {counts['total']} total.\n")
    if int(counts["executed"]) == 0:
        raise SystemExit("No tests ran.")

    coverage = ElementTree.parse(one_file(directory, "*/coverage.cobertura.xml")).getroot()
    print("| API coverage | Covered | Total | Rate |")
    print("| --- | ---: | ---: | ---: |")
    for metric in ("lines", "branches"):
        covered = int(coverage.attrib[f"{metric}-covered"])
        total = int(coverage.attrib[f"{metric}-valid"])
        print(f"| {metric.title()} | {covered} | {total} | {covered / total:.2%} |")
    print("\nExcludes generated migrations, the model snapshot and the test credential stub.\n")

    # Coverlet also emits method-level copies. Use class lines only and count each location once.
    lines = {}
    for cls in coverage.iter("class"):
        for line in cls.findall("lines/line"):
            key = cls.attrib["filename"], line.attrib["number"]
            lines[key] = lines.get(key, False) or int(line.attrib["hits"]) > 0
    if not lines:
        raise SystemExit("Missing API source lines.")
    return lines, int(counts["failed"])


def main(paths):
    if len(paths) not in (1, 2):
        raise SystemExit("Usage: coverage_summary.py RESULTS_DIRECTORY [SECOND_RESULTS_DIRECTORY]")
    results = [summarize(Path(path)) for path in paths]
    if len(results) == 2:
        first, second = (lines for lines, _ in results)
        if first.keys() != second.keys():
            raise SystemExit("Coverage reports have different source lines. Use the same build.")
        covered = sum(first[key] or second[key] for key in first)
        print(f"**Combined API lines** {covered} / {len(first)} ({covered / len(first):.2%})")
    if any(failed for _, failed in results):
        raise SystemExit("Tests failed. See the test step and TRX results.")


if __name__ == "__main__":
    main(sys.argv[1:])
