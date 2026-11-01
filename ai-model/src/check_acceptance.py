"""
Pakistani acceptance cases — score recommended tests against expected_tests.

PASS if every expected test appears in recommended_tests (Recommended / Likely needed).
PASS-CONSIDER if every expected test appears only when consider_tests are included.
FAIL otherwise. Also FAIL when expected_severity is set and does not match.
"""

from __future__ import annotations

from pathlib import Path

import pandas as pd

from src.config import ACCEPTANCE_CASES_CSV, REPORTS_DIR
from src.predict import predict


def _split_semicolon(raw_value: object) -> list[str]:
    if raw_value is None or (isinstance(raw_value, float) and pd.isna(raw_value)):
        return []
    text = str(raw_value).strip()
    if not text or text.lower() == "nan":
        return []
    return [part.strip() for part in text.split(";") if part.strip()]


def _payload_from_row(row: pd.Series) -> dict:
    conditions = {name.lower() for name in _split_semicolon(row.get("conditions"))}
    return {
        "symptoms": _split_semicolon(row["symptoms"]),
        "age": int(row["age"]),
        "gender": str(row["gender"]).strip(),
        "duration_days": int(row["duration_days"]),
        "intensity": int(row["intensity"]),
        "frequency": 1,
        "has_diabetes": int("diabetes" in conditions),
        "has_hypertension": int("hypertension" in conditions),
        "has_asthma": int("asthma" in conditions),
    }


def _score_case(
    expected_tests: list[str],
    expected_severity: str | None,
    result: dict,
) -> tuple[str, str]:
    """
    Return (result_label, detail).

    recommended_tests use key 'test'; consider_tests use key 'name'.
    """
    recommended_names = {
        str(item.get("test", "")).strip() for item in result.get("recommended_tests", [])
    }
    consider_names = {
        str(item.get("name", item.get("test", ""))).strip()
        for item in result.get("consider_tests", [])
    }
    combined = recommended_names | consider_names

    severity_ok = True
    severity_note = ""
    if expected_severity:
        predicted = str(result.get("severity", "")).strip()
        if predicted != expected_severity:
            severity_ok = False
            severity_note = (
                f"severity expected={expected_severity} got={predicted}"
            )

    if not expected_tests:
        tests_label = "PASS"
        tests_note = "no expected_tests"
    elif all(name in recommended_names for name in expected_tests):
        tests_label = "PASS"
        tests_note = "all expected in recommended"
    elif all(name in combined for name in expected_tests):
        tests_label = "PASS-CONSIDER"
        missing_rec = [name for name in expected_tests if name not in recommended_names]
        tests_note = "expected only in consider: " + ", ".join(missing_rec)
    else:
        tests_label = "FAIL"
        missing = [name for name in expected_tests if name not in combined]
        tests_note = "missing: " + ", ".join(missing)

    if not severity_ok:
        detail = tests_note + ("; " if tests_note else "") + severity_note
        return "FAIL", detail

    return tests_label, tests_note


def run_acceptance(*, force_reload: bool = True) -> str:
    if not ACCEPTANCE_CASES_CSV.is_file():
        raise FileNotFoundError(f"Missing acceptance cases: {ACCEPTANCE_CASES_CSV}")

    cases = pd.read_csv(ACCEPTANCE_CASES_CSV)
    lines: list[str] = []
    lines.append("=" * 90)
    lines.append("ACCEPTANCE CASES (v4)")
    lines.append("=" * 90)

    header = (
        f"{'case':<6} {'sev':<10} {'recommended':<42} {'result':<14} detail"
    )
    lines.append(header)
    lines.append("-" * len(header))

    pass_count = 0
    consider_count = 0
    fail_count = 0
    all_unknown: list[str] = []

    for _, row in cases.iterrows():
        case_id = str(row["case_id"]).strip()
        payload = _payload_from_row(row)
        expected_tests = _split_semicolon(row.get("expected_tests"))
        expected_sev_raw = row.get("expected_severity")
        expected_severity = None
        if expected_sev_raw is not None and not (
            isinstance(expected_sev_raw, float) and pd.isna(expected_sev_raw)
        ):
            text = str(expected_sev_raw).strip()
            if text and text.lower() != "nan":
                expected_severity = text

        result = predict(payload, force_reload=force_reload)
        force_reload = False

        for warning in result.get("warnings") or []:
            lines.append(f"WARNING [{case_id}]: {warning}")
            if "Unknown symptoms" in warning:
                all_unknown.append(f"{case_id}: {warning}")

        label, detail = _score_case(expected_tests, expected_severity, result)
        if label == "PASS":
            pass_count += 1
        elif label == "PASS-CONSIDER":
            consider_count += 1
        else:
            fail_count += 1

        recommended = result.get("recommended_tests") or []
        if recommended:
            rec_text = ", ".join(
                f"{item['test']}({item.get('priority', '')[:3]} {item['probability']:.2f})"
                for item in recommended[:5]
            )
        else:
            rec_text = "(none)"
        if len(rec_text) > 40:
            rec_text = rec_text[:37] + "..."

        lines.append(
            f"{case_id:<6} {str(result['severity']):<10} {rec_text:<42} "
            f"{label:<14} {detail}"
        )

    total = len(cases)
    # Score: PASS and PASS-CONSIDER both count toward x/20 (tests found somewhere)
    scored = pass_count + consider_count
    lines.append("-" * 90)
    lines.append(
        f"Score: {scored}/{total}  "
        f"(PASS={pass_count}, PASS-CONSIDER={consider_count}, FAIL={fail_count})"
    )
    if all_unknown:
        lines.append("\nUnknown-symptom warnings:")
        for item in all_unknown:
            lines.append(f"  - {item}")
    lines.append("\nDone.")

    report = "\n".join(lines) + "\n"
    print(report, end="")
    return report


def save_report(report: str, output_path: Path) -> None:
    output_path.parent.mkdir(parents=True, exist_ok=True)
    output_path.write_text(report, encoding="utf-8")
    print(f"Saved -> {output_path}")


if __name__ == "__main__":
    report_text = run_acceptance(force_reload=True)
    save_report(report_text, REPORTS_DIR / "acceptance_v4.txt")
