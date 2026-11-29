"""Validate versioned observation examples or JSON streamed on stdin."""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import sys

from jsonschema import Draft202012Validator, FormatChecker


ROOT = Path(__file__).resolve().parents[1]
SCHEMA_PATH = ROOT / "contracts" / "device-observation.v1.schema.json"


def records(value: object) -> list[dict[str, object]]:
    if isinstance(value, list):
        if not all(isinstance(item, dict) for item in value):
            raise ValueError("Every observation in an array must be a JSON object.")
        return value
    if not isinstance(value, dict):
        raise ValueError("An observation must be a JSON object or an array of objects.")
    return [value]


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--stdin", action="store_true", help="Read one JSON value from stdin.")
    parser.add_argument("paths", nargs="*", type=Path, help="JSON files to validate.")
    arguments = parser.parse_args()

    schema = json.loads(SCHEMA_PATH.read_text(encoding="utf-8"))
    validator = Draft202012Validator(schema, format_checker=FormatChecker())
    sources: list[tuple[str, object]] = []

    if arguments.stdin:
        sources.append(("stdin", json.load(sys.stdin)))
    else:
        paths = arguments.paths or sorted((ROOT / "contracts" / "examples").glob("*.json"))
        for path in paths:
            sources.append((str(path), json.loads(path.read_text(encoding="utf-8"))))

    total = 0
    for source, value in sources:
        for record in records(value):
            validator.validate(record)
            total += 1
        print(f"Contract OK: {source}")

    print(f"Validated {total} observation record(s).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
