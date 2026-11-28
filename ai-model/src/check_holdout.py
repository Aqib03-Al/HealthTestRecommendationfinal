"""
Holdout cases — final check only. NEVER used for training or threshold tuning.

Same scoring as check_acceptance.py, reading data/mapping/holdout_cases.csv.
"""

from __future__ import annotations

from pathlib import Path

import pandas as pd

from src.check_acceptance import (
    _payload_from_row,
    _score_case,
    _split_semicolon,
    save_report,
)
from src.config import MAPPING_DIR, REPORTS_DIR
from src.predict import (
    _load_test_display_names,
    _test_confidences,
    build_feature_vector,
    load_model,
    predict,
)

HOLDOUT_CASES_CSV = MAPPING_DIR / "holdout_cases.csv"


def _expected_test_probabilities(
    payload: dict, expected_tests: list[str]
) -> dict[str, float]:
    bundle = load_model()
    x_row, _ = build_feature_vector(payload, list(bundle["feature_list"]))
    test_list = list(bundle["test_list"])
    confidences = _test_confidences(bundle["tests_model"], x_row, test_list)
    display_names = _load_test_display_names()
    name_to_prob: dict[str, float] = {}
    for index, column_name in enumerate(test_list):
        display = display_names.get(
            column_name,
            column_name.removeprefix("test_").replace("_", " "),
        )
        name_to_prob[display] = float(confidences[index])
    return {name: name_to_prob.get(name, 0.0) for name in expected_tests}


def run_holdout(*, force_reload: bool = True) -> str:
    if not HOLDOUT_CASES_CSV.is_file():
        raise FileNotFoundError(f"Missing holdout cases: {HOLDOUT_CASES_CSV}")

    cases = pd.read_csv(HOLDOUT_CASES_CSV)
    lines: list[str] = []
    lines.append("=" * 90)
    lines.append("HOLDOUT CASES (final check only — not used for training/tuning)")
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
    failed_cases: list[str] = []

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
        expected_probs = _expected_test_probabilities(payload, expected_tests)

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
            failed_cases.append(case_id)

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

        key_bits = ", ".join(
            f"{name}={expected_probs.get(name, 0.0):.3f}" for name in expected_tests
        )
        lines.append(
            f"{case_id:<6} {str(result['severity']):<10} {rec_text:<42} "
            f"{label:<14} {detail}"
        )
        lines.append(f"       expected probs: {key_bits if key_bits else '(none)'}")

    total = len(cases)
    scored = pass_count + consider_count
    lines.append("-" * 90)
    lines.append(
        f"Score: {scored}/{total}  "
        f"(PASS={pass_count}, PASS-CONSIDER={consider_count}, FAIL={fail_count})"
    )
    if failed_cases:
        lines.append("Failed cases: " + ", ".join(failed_cases))
    if all_unknown:
        lines.append("\nUnknown-symptom warnings:")
        for item in all_unknown:
            lines.append(f"  - {item}")
    lines.append("\nDone.")

    report = "\n".join(lines) + "\n"
    print(report, end="")
    return report


if __name__ == "__main__":
    report_text = run_holdout(force_reload=True)
    save_report(report_text, REPORTS_DIR / "holdout_results.txt")
