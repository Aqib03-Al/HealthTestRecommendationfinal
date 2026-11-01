"""
Per-test precision / recall / F1 on the held-out TEST set.

Original = first 46 tests in tests.csv (pre-curated catalogue).
New = the 16 tests added with the curated diseases.
"""

from __future__ import annotations

from pathlib import Path

import numpy as np
import pandas as pd
from sklearn.metrics import f1_score, precision_score, recall_score

from src.config import REPORTS_DIR, TESTS_CSV

N_ORIGINAL_TESTS = 46


def _display_name(column_name: str) -> str:
    return column_name.removeprefix("test_").replace("_", " ")


def _original_test_columns() -> set[str]:
    """Column names for the first N_ORIGINAL_TESTS rows of tests.csv."""
    catalogue = pd.read_csv(TESTS_CSV)
    names = [str(name).strip() for name in catalogue["TestName"].tolist()]
    original = names[:N_ORIGINAL_TESTS]
    return {f"test_{name.replace(' ', '_')}" for name in original}


def analyze_per_test_f1(
    *,
    y_true: np.ndarray,
    y_pred: np.ndarray,
    test_list: list[str],
    output_path: Path | None = None,
) -> pd.DataFrame:
    """
    Build per-test metrics, print a summary, and save CSV sorted by F1 ascending.
    """
    if y_true.shape != y_pred.shape:
        raise ValueError(
            f"y_true shape {y_true.shape} != y_pred shape {y_pred.shape}"
        )
    if y_true.shape[1] != len(test_list):
        raise ValueError(
            f"Expected {len(test_list)} test columns, got {y_true.shape[1]}"
        )

    original_columns = _original_test_columns()
    rows: list[dict] = []
    zero_positive: list[str] = []

    for index, column_name in enumerate(test_list):
        true_col = y_true[:, index]
        pred_col = y_pred[:, index]
        positives = int(true_col.sum())
        if positives == 0:
            zero_positive.append(column_name)
            precision = 0.0
            recall = 0.0
            f1 = 0.0
        else:
            precision = float(
                precision_score(true_col, pred_col, zero_division=0)
            )
            recall = float(recall_score(true_col, pred_col, zero_division=0))
            f1 = float(f1_score(true_col, pred_col, zero_division=0))

        source = "original" if column_name in original_columns else "new"
        rows.append(
            {
                "test": _display_name(column_name),
                "column": column_name,
                "source": source,
                "positives_in_test_set": positives,
                "precision": round(precision, 4),
                "recall": round(recall, 4),
                "f1": round(f1, 4),
            }
        )

    frame = pd.DataFrame(rows).sort_values(
        by=["f1", "test"], ascending=[True, True]
    ).reset_index(drop=True)

    original_f1 = frame.loc[frame["source"] == "original", "f1"]
    new_f1 = frame.loc[frame["source"] == "new", "f1"]
    # Averages over tests that had at least one positive in TEST
    original_active = frame[
        (frame["source"] == "original") & (frame["positives_in_test_set"] > 0)
    ]["f1"]
    new_active = frame[
        (frame["source"] == "new") & (frame["positives_in_test_set"] > 0)
    ]["f1"]

    print("\n" + "=" * 60)
    print("PER-TEST F1 (chosen tests model, TEST set once)")
    print("=" * 60)
    print(f"Tests total:     {len(frame)}")
    print(f"Original (first {N_ORIGINAL_TESTS}): {int((frame['source'] == 'original').sum())}")
    print(f"New:             {int((frame['source'] == 'new').sum())}")
    print(
        f"Avg F1 original (all):    {float(original_f1.mean()):.4f}  "
        f"| active only: {float(original_active.mean()) if len(original_active) else 0.0:.4f}"
    )
    print(
        f"Avg F1 new (all):         {float(new_f1.mean()):.4f}  "
        f"| active only: {float(new_active.mean()) if len(new_active) else 0.0:.4f}"
    )
    print(f"Zero-positive in TEST: {len(zero_positive)}")
    if zero_positive:
        for column_name in zero_positive:
            print(f"  - {_display_name(column_name)}")

    print("\nWorst 10 by F1:")
    print(
        f"  {'test':<36} {'src':<9} {'pos':>4} {'P':>6} {'R':>6} {'F1':>6}"
    )
    for _, row in frame.head(10).iterrows():
        print(
            f"  {row['test']:<36} {row['source']:<9} "
            f"{int(row['positives_in_test_set']):>4} "
            f"{row['precision']:6.3f} {row['recall']:6.3f} {row['f1']:6.3f}"
        )

    out = output_path or (REPORTS_DIR / "per_test_f1_v4.csv")
    out.parent.mkdir(parents=True, exist_ok=True)
    frame.to_csv(out, index=False)
    print(f"\nSaved per-test F1 -> {out}")
    return frame


if __name__ == "__main__":
    raise SystemExit(
        "Run via train_all() (python -m src.train). "
        "Standalone re-score is not implemented — needs the same TEST split."
    )
