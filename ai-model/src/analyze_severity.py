"""
Severity recall analysis (report only — does not change data or retrain).

Replays the same GroupShuffleSplit / GroupKFold OOF protocol as train.py,
then writes reports/severity_analysis.txt.
"""

from __future__ import annotations

import json

import numpy as np
import pandas as pd
from sklearn.model_selection import GroupShuffleSplit

from src.config import (
    CLEAN_DATASET_CSV,
    CURATED_SYMPTOM_SEVERITY_CSV,
    DISEASE_PROFILE_CSV,
    INTENSITY_RANGE_BY_SEVERITY,
    MODELS_DIR,
    RANDOM_STATE,
    REPORTS_DIR,
    SEVERITY_AGE_OLD_MIN,
    SEVERITY_AGE_YOUNG_MAX,
    SEVERITY_BASE_POINTS,
    SEVERITY_CONDITION_POINTS_MAX,
    SEVERITY_DURATION_THRESHOLD_DAYS,
    SEVERITY_INTENSITY_HIGH,
    SEVERITY_INTENSITY_MID_MAX,
    SEVERITY_INTENSITY_MID_MIN,
    SEVERITY_LABEL_MILD_MAX,
    SEVERITY_LABEL_MODERATE_MAX,
    SEVERITY_POINTS_AGE,
    SEVERITY_POINTS_HIGH_SYMPTOM_WEIGHT,
    SEVERITY_POINTS_INTENSITY_HIGH,
    SEVERITY_POINTS_INTENSITY_MID,
    SEVERITY_POINTS_LONG_DURATION,
    SEVERITY_POINTS_PER_CONDITION,
    SEVERITY_SYMPTOM_WEIGHT_THRESHOLD,
    TRAINING_DATA_CSV,
)
from src.prepare_data import load_severity_weight_map, normalize_symptom_name
from src.train import (
    N_CV_SPLITS,
    SEVERITY_LABELS,
    _encode_gender_if_text,
    _load_feature_and_test_lists,
    _oof_severity_proba,
    _severity_estimator,
)

# 24 diseases added in the latest expansion
NEW_DISEASES = [
    "Gastritis",
    "Gallstones (Cholecystitis)",
    "Appendicitis",
    "Acute pancreatitis",
    "Benign prostatic hyperplasia (BPH)",
    "Prostatitis",
    "Polycystic ovary syndrome (PCOS)",
    "Ovarian cyst",
    "Uterine fibroids",
    "Vaginal infection",
    "Pelvic inflammatory disease (PID)",
    "Mastitis",
    "Gout",
    "Sciatica",
    "Osteoporosis",
    "Eczema",
    "Skin abscess (Boil)",
    "Shingles",
    "Fungal nail infection",
    "Angina",
    "Heart failure",
    "Dental caries",
    "Tooth abscess",
    "Otitis externa",
]


def _label_from_proba(proba_row: np.ndarray, t_severe: float) -> str:
    classes = list(SEVERITY_LABELS)
    severe_idx = classes.index("Severe")
    if float(proba_row[severe_idx]) >= t_severe:
        return "Severe"
    other = [(i, float(proba_row[i])) for i in range(len(classes)) if i != severe_idx]
    return classes[max(other, key=lambda item: item[1])[0]]


def _per_disease_severe_table(
    diseases: np.ndarray,
    y_true: np.ndarray,
    y_pred: np.ndarray,
) -> pd.DataFrame:
    rows: list[dict] = []
    for disease_name in sorted(set(diseases.tolist())):
        mask = diseases == disease_name
        true_severe = (y_true[mask] == "Severe")
        n_severe = int(true_severe.sum())
        if n_severe == 0:
            continue
        pred_for_severe = y_pred[mask][true_severe]
        n_correct = int((pred_for_severe == "Severe").sum())
        n_to_mod = int((pred_for_severe == "Moderate").sum())
        n_to_mild = int((pred_for_severe == "Mild").sum())
        recall = n_correct / n_severe
        rows.append(
            {
                "Disease": disease_name,
                "n_Severe": n_severe,
                "Severe_recall": recall,
                "pred_Moderate": n_to_mod,
                "pred_Mild": n_to_mild,
                "pred_Severe": n_correct,
            }
        )
    table = pd.DataFrame(rows)
    if table.empty:
        return table
    return table.sort_values(
        ["Severe_recall", "n_Severe"], ascending=[True, False]
    ).reset_index(drop=True)


def _points_breakdown_example(
    base_severity: str,
    intensity: int,
    duration_days: int,
    is_chronic: bool,
    age: int,
    has_diabetes: int,
    has_hypertension: int,
    has_asthma: int,
    symptom_weight_sum: int,
) -> tuple[int, str, list[str]]:
    """Mirror prepare_data._compute_severity_label and return (points, label, parts)."""
    parts: list[str] = []
    points = SEVERITY_BASE_POINTS[base_severity]
    parts.append(f"BaseSeverity {base_severity} -> +{SEVERITY_BASE_POINTS[base_severity]}")

    if intensity >= SEVERITY_INTENSITY_HIGH:
        points += SEVERITY_POINTS_INTENSITY_HIGH
        parts.append(
            f"intensity {intensity} >= {SEVERITY_INTENSITY_HIGH} "
            f"-> +{SEVERITY_POINTS_INTENSITY_HIGH}"
        )
    elif SEVERITY_INTENSITY_MID_MIN <= intensity <= SEVERITY_INTENSITY_MID_MAX:
        points += SEVERITY_POINTS_INTENSITY_MID
        parts.append(
            f"intensity {intensity} in "
            f"{SEVERITY_INTENSITY_MID_MIN}..{SEVERITY_INTENSITY_MID_MAX} "
            f"-> +{SEVERITY_POINTS_INTENSITY_MID}"
        )
    else:
        parts.append(f"intensity {intensity} -> +0")

    if (not is_chronic) and duration_days > SEVERITY_DURATION_THRESHOLD_DAYS:
        points += SEVERITY_POINTS_LONG_DURATION
        parts.append(
            f"acute duration {duration_days}d > "
            f"{SEVERITY_DURATION_THRESHOLD_DAYS} -> +{SEVERITY_POINTS_LONG_DURATION}"
        )

    if age >= SEVERITY_AGE_OLD_MIN or age <= SEVERITY_AGE_YOUNG_MAX:
        points += SEVERITY_POINTS_AGE
        parts.append(f"age {age} (young/old bonus) -> +{SEVERITY_POINTS_AGE}")

    condition_count = has_diabetes + has_hypertension + has_asthma
    cond_pts = min(
        condition_count * SEVERITY_POINTS_PER_CONDITION,
        SEVERITY_CONDITION_POINTS_MAX,
    )
    if cond_pts:
        points += cond_pts
        parts.append(f"conditions x{condition_count} -> +{cond_pts}")

    if symptom_weight_sum >= SEVERITY_SYMPTOM_WEIGHT_THRESHOLD:
        points += SEVERITY_POINTS_HIGH_SYMPTOM_WEIGHT
        parts.append(
            f"symptom_weight_sum {symptom_weight_sum} >= "
            f"{SEVERITY_SYMPTOM_WEIGHT_THRESHOLD} "
            f"-> +{SEVERITY_POINTS_HIGH_SYMPTOM_WEIGHT}"
        )
    else:
        parts.append(
            f"symptom_weight_sum {symptom_weight_sum} < "
            f"{SEVERITY_SYMPTOM_WEIGHT_THRESHOLD} -> +0"
        )

    if points <= SEVERITY_LABEL_MILD_MAX:
        label = "Mild"
    elif points <= SEVERITY_LABEL_MODERATE_MAX:
        label = "Moderate"
    else:
        label = "Severe"
    parts.append(
        f"total points={points} "
        f"(Mild<={SEVERITY_LABEL_MILD_MAX}, "
        f"Moderate<={SEVERITY_LABEL_MODERATE_MAX}, else Severe) -> {label}"
    )
    return points, label, parts


def _active_symptoms(row: pd.Series, symptom_names: list[str]) -> list[str]:
    return [name for name in symptom_names if int(row.get(name, 0)) == 1]


def build_report() -> str:
    metrics = json.loads((MODELS_DIR / "metrics.json").read_text(encoding="utf-8"))
    t_severe = float(metrics["t_severe"])
    sev_model_name = metrics["selection"]["best_severity_model"]
    rf_params = metrics["rf_params"]["severity"]

    clean = pd.read_csv(CLEAN_DATASET_CSV)
    id_to_disease = {
        int(row["base_id"]): str(row["Disease"]).strip()
        for _, row in clean.iterrows()
    }
    profile = pd.read_csv(DISEASE_PROFILE_CSV).drop_duplicates(
        subset=["Disease"], keep="last"
    )
    profile_by = {
        str(row["Disease"]).strip(): row for _, row in profile.iterrows()
    }

    data = pd.read_csv(TRAINING_DATA_CSV)
    feature_list, _ = _load_feature_and_test_lists()
    data, feature_list = _encode_gender_if_text(data, feature_list)
    symptom_names = [
        name
        for name in feature_list
        if name
        not in {
            "age",
            "gender",
            "duration_days",
            "intensity",
            "frequency",
            "has_diabetes",
            "has_hypertension",
            "has_asthma",
        }
    ]

    x_all = data[feature_list].to_numpy()
    y_severity = data["severity"].astype(str).to_numpy()
    groups = data["base_id"].to_numpy()
    diseases_all = np.array([id_to_disease[int(g)] for g in groups])

    splitter = GroupShuffleSplit(
        n_splits=1, test_size=0.2, random_state=RANDOM_STATE
    )
    train_idx, test_idx = next(splitter.split(x_all, y_severity, groups))
    x_train, x_test = x_all[train_idx], x_all[test_idx]
    y_train, y_test = y_severity[train_idx], y_severity[test_idx]
    groups_train = groups[train_idx]
    diseases_train = diseases_all[train_idx]
    diseases_test = diseases_all[test_idx]

    estimator = _severity_estimator(sev_model_name, rf_params)
    oof_proba = _oof_severity_proba(estimator, x_train, y_train, groups_train)
    oof_pred = np.array(
        [_label_from_proba(row, t_severe) for row in oof_proba]
    )

    # Fit on full TRAIN (same as final model) and score TEST once
    fitted = _severity_estimator(sev_model_name, rf_params)
    fitted.fit(x_train, y_train)
    test_proba = fitted.predict_proba(x_test)
    # Align class order to SEVERITY_LABELS
    class_to_idx = {label: i for i, label in enumerate(fitted.classes_)}
    ordered = np.zeros((len(test_proba), len(SEVERITY_LABELS)), dtype=float)
    for i, label in enumerate(SEVERITY_LABELS):
        ordered[:, i] = test_proba[:, class_to_idx[label]]
    test_pred = np.array(
        [_label_from_proba(row, t_severe) for row in ordered]
    )

    oof_table = _per_disease_severe_table(diseases_train, y_train, oof_pred)
    test_table = _per_disease_severe_table(diseases_test, y_test, test_pred)

    weight_map = load_severity_weight_map()
    curated_weights: dict[str, int] = {}
    if CURATED_SYMPTOM_SEVERITY_CSV.is_file():
        curated_sev = pd.read_csv(CURATED_SYMPTOM_SEVERITY_CSV)
        for _, row in curated_sev.iterrows():
            curated_weights[normalize_symptom_name(row["Symptom"])] = int(row["weight"])

    lines: list[str] = []
    lines.append("SEVERITY ANALYSIS (report only — no fixes applied)")
    lines.append("=" * 78)
    lines.append(
        f"Severity model={sev_model_name}  t_severe={t_severe}  "
        f"random_state={RANDOM_STATE}"
    )
    lines.append(
        f"Train rows={len(train_idx)}  Test rows={len(test_idx)}  "
        f"(GroupShuffleSplit base_id, OOF via GroupKFold n={N_CV_SPLITS})"
    )
    lines.append("")
    lines.append("Points system reminder:")
    lines.append(
        f"  Base: Mild={SEVERITY_BASE_POINTS['Mild']}, "
        f"Moderate={SEVERITY_BASE_POINTS['Moderate']}, "
        f"Severe={SEVERITY_BASE_POINTS['Severe']}"
    )
    lines.append(
        f"  Intensity: >={SEVERITY_INTENSITY_HIGH} +{SEVERITY_POINTS_INTENSITY_HIGH}; "
        f"{SEVERITY_INTENSITY_MID_MIN}-{SEVERITY_INTENSITY_MID_MAX} "
        f"+{SEVERITY_POINTS_INTENSITY_MID}"
    )
    lines.append(
        f"  Duration (acute only) >{SEVERITY_DURATION_THRESHOLD_DAYS}d "
        f"+{SEVERITY_POINTS_LONG_DURATION}; "
        f"age <= {SEVERITY_AGE_YOUNG_MAX} or >= {SEVERITY_AGE_OLD_MIN} "
        f"+{SEVERITY_POINTS_AGE}"
    )
    lines.append(
        f"  Conditions +{SEVERITY_POINTS_PER_CONDITION}/ea (cap "
        f"{SEVERITY_CONDITION_POINTS_MAX}); "
        f"symptom weight sum >={SEVERITY_SYMPTOM_WEIGHT_THRESHOLD} "
        f"+{SEVERITY_POINTS_HIGH_SYMPTOM_WEIGHT}"
    )
    lines.append(
        f"  Labels: points <={SEVERITY_LABEL_MILD_MAX} Mild; "
        f"<={SEVERITY_LABEL_MODERATE_MAX} Moderate; else Severe"
    )
    lines.append(
        f"  Intensity sample range for BaseSeverity Severe: "
        f"{INTENSITY_RANGE_BY_SEVERITY['Severe']}"
    )

    # Overall confusion-style counts
    def _severe_confusions(y_true, y_pred, label: str) -> None:
        mask = y_true == "Severe"
        n = int(mask.sum())
        to_mod = int(((y_pred == "Moderate") & mask).sum())
        to_mild = int(((y_pred == "Mild") & mask).sum())
        ok = int(((y_pred == "Severe") & mask).sum())
        lines.append(
            f"  {label}: n_Severe={n}  recall={ok / n if n else 0:.3f}  "
            f"->Moderate={to_mod}  ->Mild={to_mild}"
        )

    lines.append("")
    lines.append("Overall Severe confusions")
    _severe_confusions(y_train, oof_pred, "OOF train")
    _severe_confusions(y_test, test_pred, "TEST once")

    lines.append("")
    lines.append("=" * 78)
    lines.append("A) Per-disease Severe recall (OOF TRAIN) — worst first")
    lines.append("=" * 78)
    lines.append(
        f"{'Disease':<42} {'nSev':>5} {'recall':>7} {'->Mod':>5} {'->Mild':>6}"
    )
    lines.append("-" * 78)
    for _, row in oof_table.iterrows():
        lines.append(
            f"{row['Disease']:<42} {int(row['n_Severe']):>5} "
            f"{row['Severe_recall']:>7.3f} {int(row['pred_Moderate']):>5} "
            f"{int(row['pred_Mild']):>6}"
        )

    lines.append("")
    lines.append("=" * 78)
    lines.append("A2) Per-disease Severe recall (TEST once) — worst first")
    lines.append("=" * 78)
    lines.append(
        f"{'Disease':<42} {'nSev':>5} {'recall':>7} {'->Mod':>5} {'->Mild':>6}"
    )
    lines.append("-" * 78)
    if test_table.empty:
        lines.append("  (no Severe rows in TEST)")
    else:
        for _, row in test_table.iterrows():
            lines.append(
                f"{row['Disease']:<42} {int(row['n_Severe']):>5} "
                f"{row['Severe_recall']:>7.3f} {int(row['pred_Moderate']):>5} "
                f"{int(row['pred_Mild']):>6}"
            )

    # Worst 5 on OOF (prefer diseases with enough Severe support)
    worst = oof_table.head(5)
    lines.append("")
    lines.append("=" * 78)
    lines.append("B) Worst 5 diseases on OOF TRAIN — label recipe + weights")
    lines.append("=" * 78)

    train_df = data.iloc[train_idx].copy()
    train_df["Disease"] = diseases_train
    train_df["y_pred_oof"] = oof_pred

    for rank, (_, row) in enumerate(worst.iterrows(), start=1):
        disease_name = row["Disease"]
        profile_row = profile_by.get(disease_name)
        base_sev = (
            str(profile_row["BaseSeverity"]).strip() if profile_row is not None else "?"
        )
        chronic = (
            str(profile_row["Chronic"]).strip() == "Yes"
            if profile_row is not None
            else False
        )
        lines.append("")
        lines.append(f"{rank}. {disease_name}")
        lines.append(
            f"   BaseSeverity={base_sev}  Chronic={chronic}  "
            f"OOF Severe recall={row['Severe_recall']:.3f} "
            f"(n={int(row['n_Severe'])}, "
            f"->Mod={int(row['pred_Moderate'])}, "
            f"->Mild={int(row['pred_Mild'])})"
        )

        # Label distribution in training for this disease
        sub = train_df[train_df["Disease"] == disease_name]
        label_counts = sub["severity"].value_counts().to_dict()
        lines.append(f"   TRAIN label mix: {label_counts}")

        # Example: one true-Severe row predicted Moderate (else any Severe)
        confusions = sub[
            (sub["severity"] == "Severe") & (sub["y_pred_oof"] == "Moderate")
        ]
        example = confusions.iloc[0] if len(confusions) else None
        if example is None:
            severe_rows = sub[sub["severity"] == "Severe"]
            example = severe_rows.iloc[0] if len(severe_rows) else None
        if example is None:
            lines.append("   (no Severe training rows to inspect)")
            continue

        active = _active_symptoms(example, symptom_names)
        weight_sum = sum(int(weight_map.get(s, 0)) for s in active)
        points, label, parts = _points_breakdown_example(
            base_severity=base_sev if base_sev in SEVERITY_BASE_POINTS else "Moderate",
            intensity=int(example["intensity"]),
            duration_days=int(example["duration_days"]),
            is_chronic=chronic,
            age=int(example["age"]),
            has_diabetes=int(example["has_diabetes"]),
            has_hypertension=int(example["has_hypertension"]),
            has_asthma=int(example["has_asthma"]),
            symptom_weight_sum=weight_sum,
        )
        lines.append(
            f"   Example row: age={int(example['age'])} "
            f"intensity={int(example['intensity'])} "
            f"duration={int(example['duration_days'])}d "
            f"true={example['severity']} oof_pred={example['y_pred_oof']}"
        )
        lines.append(f"   Active symptoms ({len(active)}): {', '.join(active)}")
        weight_bits = []
        for symptom in active:
            w = int(weight_map.get(symptom, 0))
            tag = " [curated]" if symptom in curated_weights else ""
            weight_bits.append(f"{symptom}={w}{tag}")
        lines.append(f"   Symptom weights: {', '.join(weight_bits)}")
        lines.append(f"   Weight sum={weight_sum}; points={points} -> label {label}")
        for part in parts:
            lines.append(f"     - {part}")

        # How often BaseSeverity Severe still lands Moderate in TRAIN labels
        if base_sev == "Severe":
            n_lab = len(sub)
            n_lab_sev = int((sub["severity"] == "Severe").sum())
            n_lab_mod = int((sub["severity"] == "Moderate").sum())
            n_lab_mild = int((sub["severity"] == "Mild").sum())
            lines.append(
                f"   Label leakage note: even with BaseSeverity=Severe, "
                f"TRAIN labels are Mild={n_lab_mild} Mod={n_lab_mod} "
                f"Sev={n_lab_sev} / {n_lab} "
                f"(points system can land Moderate when intensity/weights low)"
            )

    lines.append("")
    lines.append("=" * 78)
    lines.append("C) New diseases with BaseSeverity=Severe — TRAIN label mix")
    lines.append("=" * 78)
    lines.append(
        "Question: do new 'Severe' profile diseases mostly get Moderate labels?"
    )
    lines.append("")
    lines.append(
        f"{'Disease':<42} {'Base':>8} {'Mild':>5} {'Mod':>5} {'Sev':>5} "
        f"{'%Sev':>6} {'%Mod':>6}"
    )
    lines.append("-" * 78)
    full_df = data.copy()
    full_df["Disease"] = diseases_all
    new_severe_notes: list[str] = []
    for disease_name in NEW_DISEASES:
        profile_row = profile_by.get(disease_name)
        if profile_row is None:
            continue
        base_sev = str(profile_row["BaseSeverity"]).strip()
        sub = full_df[full_df["Disease"] == disease_name]
        if sub.empty:
            continue
        n = len(sub)
        n_mild = int((sub["severity"] == "Mild").sum())
        n_mod = int((sub["severity"] == "Moderate").sum())
        n_sev = int((sub["severity"] == "Severe").sum())
        pct_sev = 100.0 * n_sev / n
        pct_mod = 100.0 * n_mod / n
        marker = ""
        if base_sev == "Severe" and pct_mod > pct_sev:
            marker = "  << mostly Moderate labels (vs Severe)"
            new_severe_notes.append(disease_name)
        lines.append(
            f"{disease_name:<42} {base_sev:>8} {n_mild:>5} {n_mod:>5} {n_sev:>5} "
            f"{pct_sev:>5.1f}% {pct_mod:>5.1f}%{marker}"
        )

    lines.append("")
    if new_severe_notes:
        lines.append(
            "New BaseSeverity=Severe diseases where Moderate labels outnumber "
            f"Severe: {', '.join(new_severe_notes)}"
        )
    else:
        lines.append(
            "No new BaseSeverity=Severe disease has Moderate labels outnumbering Severe."
        )

    lines.append("")
    lines.append(
        f"Note: BaseSeverity=Severe starts at {SEVERITY_BASE_POINTS['Severe']} points "
        f"(intensity range {INTENSITY_RANGE_BY_SEVERITY['Severe']}). Because "
        f"{SEVERITY_BASE_POINTS['Severe']} > SEVERITY_LABEL_MODERATE_MAX="
        f"{SEVERITY_LABEL_MODERATE_MAX}, those diseases are ALWAYS labeled Severe "
        "in training_data (100% Sev above). Any Moderate predictions on them are "
        "model errors, not label-generation issues."
    )

    lines.append("")
    lines.append("=" * 78)
    lines.append("D) Proposed fixes (NOT APPLIED)")
    lines.append("=" * 78)

    # Derive proposals from evidence
    test_sev_recall = float(metrics.get("severe_recall_test", 0))
    lines.append(
        f"Current TEST Severe recall (t_severe={t_severe}): {test_sev_recall:.3f}"
    )
    lines.append("")
    lines.append(
        "1) Lower t_severe (e.g. 0.45 -> 0.40 or 0.35) using OOF grid only.\n"
        "   Expected: higher Severe recall (more true-Severe kept), some Mild/Moderate\n"
        "   precision drop. Does not change training labels. Safe first lever."
    )
    lines.append("")
    lines.append(
        "2) Raise BaseSeverity or add a minimum-label floor for clinically critical\n"
        "   new diseases that are currently BaseSeverity=Moderate but under-called\n"
        "   as Severe by the model (only if profile BaseSeverity is Moderate).\n"
        "   Expected: more Severe training labels for those diseases -> model learns\n"
        "   higher P(Severe). Do not invent diseases/tests; only adjust profile field."
    )
    lines.append("")
    lines.append(
        "3) Increase curated symptom weights for hallmark severe symptoms of the\n"
        "   worst-recall diseases (or lower SEVERITY_SYMPTOM_WEIGHT_THRESHOLD from 30),\n"
        "   so the +1 weight-sum bonus fires more often on sparse rows.\n"
        "   Expected: slightly more Severe labels on borderline rows; helps when\n"
        "   BaseSeverity is Moderate. Note: BaseSeverity=Severe already always labels\n"
        "   Severe (6 base points > Moderate max 5), so weight tweaks won't change\n"
        "   those labels - only help Moderate-base diseases and SHAP/features."
    )

    # Clarify BaseSeverity Severe label invariance
    lines.append("")
    lines.append("Important invariant:")
    lines.append(
        f"  SEVERITY_BASE_POINTS['Severe']={SEVERITY_BASE_POINTS['Severe']} and "
        f"SEVERITY_LABEL_MODERATE_MAX={SEVERITY_LABEL_MODERATE_MAX}, so any row with "
        "BaseSeverity=Severe is ALWAYS labeled Severe in training_data. "
        "If Angina/Heart failure/etc. show Moderate predictions, that is model "
        "confusion (Severe->Moderate), not label generation producing Moderate."
    )

    lines.append("")
    lines.append("Done.")
    return "\n".join(lines) + "\n"


def main() -> None:
    report = build_report()
    REPORTS_DIR.mkdir(parents=True, exist_ok=True)
    out_path = REPORTS_DIR / "severity_analysis.txt"
    out_path.write_text(report, encoding="utf-8")
    # Windows consoles may be cp1252; keep file UTF-8 and print safely.
    try:
        print(report)
    except UnicodeEncodeError:
        print(report.encode("ascii", errors="replace").decode("ascii"))
    print(f"Saved -> {out_path}")


if __name__ == "__main__":
    main()
