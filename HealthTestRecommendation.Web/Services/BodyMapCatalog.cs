namespace HealthTestRecommendation.Web.Services;

public sealed record BodySubArea(string Id, string Label, IReadOnlyList<string> Features);

public sealed record BodyRegion(
    string Id,
    string Label,
    string View,
    bool ShowLeader,
    IReadOnlyList<BodySubArea> SubAreas);

public sealed record HistoryFeature(string Feature, string Label);

/// <summary>
/// Maps ML symptom features onto clinical body regions / sub-areas for the symptom picker UI.
/// A feature may appear in more than one region (e.g. flank_pain in urinary and back).
/// </summary>
public static class BodyMapCatalog
{
    public const int MaxVisibleChips = 12;

    /// <summary>Shown only via search — never as region chips.</summary>
    public static readonly HashSet<string> SearchOnlyFeatures = new(StringComparer.Ordinal)
    {
        "acute_liver_failure",
        "fluid_overload",
        "irregular_sugar_level",
        "toxic_look_(typhos)",
        "coma",
        "stomach_bleeding"
    };

    /// <summary>Visible only when patient gender is Male.</summary>
    public static readonly HashSet<string> MaleOnlyFeatures = new(StringComparer.Ordinal)
    {
        "weak_urine_stream",
        "incomplete_bladder_emptying",
        "testicular_pain",
        "painful_ejaculation"
    };

    /// <summary>Visible only when patient gender is Female.</summary>
    public static readonly HashSet<string> FemaleOnlyFeatures = new(StringComparer.Ordinal)
    {
        "heavy_menstrual_bleeding",
        "painful_periods",
        "abnormal_vaginal_discharge",
        "vaginal_itching_or_soreness",
        "bleeding_between_periods",
        "breast_lump_or_swelling",
        "nipple_discharge",
        "excessive_hair_growth",
        "abnormal_menstruation"
    };

    public static bool IsVisibleForGender(string feature, string? patientGender)
    {
        var gender = AssessmentCatalog.NormalizePatientGender(patientGender);
        if (MaleOnlyFeatures.Contains(feature))
            return gender == null || gender == "Male";
        if (FemaleOnlyFeatures.Contains(feature))
            return gender == null || gender == "Female";
        return true;
    }

    /// <summary>Optional medical-history / risk factors (collapsible UI).</summary>
    public static readonly IReadOnlyList<HistoryFeature> HistoryFeatures = new[]
    {
        new HistoryFeature("family_history", "Family history of illness"),
        new HistoryFeature("history_of_alcohol_consumption", "Regular alcohol use"),
        new HistoryFeature("receiving_blood_transfusion", "Had a blood transfusion"),
        new HistoryFeature("receiving_unsterile_injections", "Had injections with unsafe needles"),
        new HistoryFeature("extra_marital_contacts", "High-risk exposure")
    };

    private static readonly HashSet<string> HistoryFeatureSet =
        HistoryFeatures.Select(h => h.Feature).ToHashSet(StringComparer.Ordinal);

    /// <summary>Preferred chip order for Whole body (and used as a global boost).</summary>
    private static readonly string[] WholeBodyPreferred =
    {
        "high_fever", "mild_fever", "fatigue", "chills", "sweating", "lethargy",
        "weight_loss", "night_sweats", "excessive_thirst", "excessive_hunger",
        "pale_skin", "dehydration"
    };

    public static readonly IReadOnlyList<BodyRegion> Regions = Build();

    public static bool IsHistoryFeature(string feature) => HistoryFeatureSet.Contains(feature);

    public static bool IsSearchOnlyFeature(string feature) => SearchOnlyFeatures.Contains(feature);

    public static bool IsChipEligible(string feature) =>
        !IsSearchOnlyFeature(feature) && !IsHistoryFeature(feature);

    public static string RegionLabel(string regionId) =>
        Regions.FirstOrDefault(r => r.Id == regionId)?.Label
        ?? AssessmentCatalog.ToDisplayName(regionId);

    public static BodyRegion? Find(string regionId) =>
        Regions.FirstOrDefault(r => r.Id.Equals(regionId, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<string> FeaturesFor(string regionId, string? subAreaId = null)
    {
        var region = Find(regionId);
        if (region == null) return Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(subAreaId) || region.SubAreas.Count <= 1)
            return region.SubAreas.SelectMany(s => s.Features).Distinct(StringComparer.Ordinal).ToList();

        var sub = region.SubAreas.FirstOrDefault(s => s.Id.Equals(subAreaId, StringComparison.OrdinalIgnoreCase));
        return sub?.Features ?? Array.Empty<string>();
    }

    /// <summary>Chip features for a region (excludes search-only and history items).</summary>
    public static IReadOnlyList<string> ChipFeaturesFor(string regionId, string? subAreaId = null) =>
        OrderFeatures(FeaturesFor(regionId, subAreaId).Where(IsChipEligible));

    /// <summary>Primary region used when grouping selected chips.</summary>
    public static string PrimaryRegion(string feature)
    {
        if (IsHistoryFeature(feature)) return "general";

        foreach (var region in Regions)
        {
            if (region.Id is "skin" or "general") continue;
            if (region.SubAreas.Any(s => s.Features.Contains(feature, StringComparer.Ordinal)))
                return region.Id;
        }

        if (Regions.First(r => r.Id == "skin").SubAreas.Any(s => s.Features.Contains(feature, StringComparer.Ordinal)))
            return "skin";
        return "general";
    }

    public static IReadOnlyList<string> OrderFeatures(IEnumerable<string> features)
    {
        var preferred = WholeBodyPreferred
            .Select((feature, index) => (feature, index))
            .ToDictionary(x => x.feature, x => x.index, StringComparer.Ordinal);

        var commonRank = AssessmentCatalog.CommonSymptoms
            .Select((item, index) => (item.Feature, index))
            .ToDictionary(x => x.Feature, x => x.index, StringComparer.Ordinal);

        return features
            .Distinct(StringComparer.Ordinal)
            .OrderBy(f => preferred.TryGetValue(f, out var p) ? p : 500)
            .ThenBy(f => commonRank.TryGetValue(f, out var rank) ? rank : 1000)
            .ThenBy(AssessmentCatalog.ToDisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IReadOnlyList<BodyRegion> Build() => new List<BodyRegion>
    {
        new("head", "Head", "both", true, new[]
        {
            new BodySubArea("head", "Head", new[]
            {
                "headache", "spinning_movements", "sinus_pressure", "puffy_face_and_eyes", "dizziness"
            }),
            new BodySubArea("eyes", "Eyes", new[]
            {
                "pain_behind_the_eyes", "blurred_and_distorted_vision", "sensitivity_to_light",
                "redness_of_eyes", "watering_from_eyes", "visual_disturbances", "yellowing_of_eyes"
            }),
            new BodySubArea("ears", "Ears", new[]
            {
                "ear_pain", "ear_discharge", "reduced_hearing", "ear_itching", "ear_fullness"
            }),
            new BodySubArea("teeth", "Teeth & gums", new[]
            {
                "toothache", "tooth_sensitivity", "tooth_discolouration", "gum_pain", "swollen_jaw"
            }),
            new BodySubArea("nerves", "Brain & nerves", new[]
            {
                "dizziness", "slurred_speech", "weakness_of_one_body_side", "face_drooping",
                "loss_of_balance", "altered_sensorium", "lack_of_concentration", "unsteadiness",
                "coma", "depression", "anxiety", "irritability", "mood_swings"
            })
        }),
        new("throat", "Throat / neck", "both", true, new[]
        {
            new BodySubArea("throat", "Throat & neck", new[]
            {
                "throat_irritation", "patches_in_throat", "swollen_tonsils", "painful_swallowing",
                "neck_pain", "stiff_neck", "runny_nose", "continuous_sneezing", "swelled_lymph_nodes",
                "loss_of_smell", "red_sore_around_nose"
            })
        }),
        new("chest", "Chest", "front", true, new[]
        {
            new BodySubArea("breathing", "Breathing & lungs", new[]
            {
                "cough", "breathlessness", "phlegm", "blood_in_sputum", "wheezing", "whooping_cough",
                "congestion", "mucoid_sputum", "rusty_sputum", "chest_pain", "chest_pain_on_exertion",
                "pain_radiating_to_arm_or_jaw", "breathlessness_lying_flat", "cough_at_night"
            }),
            new BodySubArea("heart", "Heart", new[]
            {
                "chest_pain", "fast_heart_rate", "palpitations", "chest_pain_on_exertion",
                "pain_radiating_to_arm_or_jaw"
            }),
            new BodySubArea("breast", "Breast", new[]
            {
                "breast_pain", "breast_lump_or_swelling", "nipple_discharge"
            })
        }),
        new("stomach", "Stomach", "front", true, new[]
        {
            new BodySubArea("stomach", "Stomach & digestion", new[]
            {
                "stomach_pain", "abdominal_pain", "belly_pain", "diarrhoea", "nausea", "vomiting",
                "constipation", "bloody_stool", "acidity", "indigestion", "cramps",
                "distention_of_abdomen", "swelling_of_stomach", "loss_of_appetite", "passage_of_gases",
                "stomach_bleeding", "ulcers_on_tongue", "pain_during_bowel_movements",
                "pain_in_anal_region", "irritation_in_anus", "worms_in_stool",
                "early_satiety", "upper_right_abdominal_pain", "lower_right_abdominal_pain",
                "pain_relieved_by_leaning_forward", "pain_radiating_to_right_shoulder"
            })
        }),
        new("urinary", "Urinary / pelvis", "front", true, new[]
        {
            new BodySubArea("urinary", "Urinary & kidney area", new[]
            {
                "burning_micturition", "blood_in_urine", "foul_smell_of_urine", "polyuria",
                "continuous_feel_of_urine", "dark_urine", "yellow_urine", "reduced_urine",
                "flank_pain", "pain_radiating_to_groin", "spotting_urination", "bladder_discomfort",
                "weak_urine_stream", "incomplete_bladder_emptying", "testicular_pain",
                "painful_ejaculation", "pelvic_pain", "heavy_menstrual_bleeding", "painful_periods",
                "abnormal_vaginal_discharge", "vaginal_itching_or_soreness", "bleeding_between_periods",
                "pain_during_intercourse", "infertility", "abnormal_menstruation"
            })
        }),
        new("limbs", "Arms, legs & joints", "both", true, new[]
        {
            new BodySubArea("limbs", "Arms, legs & joints", new[]
            {
                "cold_hands_and_feets", "swollen_extremeties", "brittle_nails", "inflammatory_nails",
                "small_dents_in_nails", "weakness_in_limbs", "muscle_pain", "joint_pain",
                "swelling_joints", "movement_stiffness", "knee_pain", "hip_joint_pain",
                "painful_walking", "swollen_legs", "swollen_blood_vessels", "prominent_veins_on_calf",
                "muscle_weakness", "muscle_wasting", "big_toe_pain", "warm_red_joint",
                "shooting_leg_pain", "tingling_in_legs", "numbness_in_legs",
                "thick_discoloured_nails", "nail_separating_from_bed"
            })
        }),
        new("back", "Back", "back", true, new[]
        {
            new BodySubArea("back", "Upper & lower back", new[]
            {
                "back_pain", "neck_pain", "flank_pain", "pain_radiating_to_groin",
                "muscle_pain", "muscle_weakness", "bone_pain",
                "fracture_after_minor_injury", "stooped_posture_or_height_loss"
            })
        }),
        new("skin", "Skin", "extra", false, new[]
        {
            new BodySubArea("skin", "Skin", new[]
            {
                "itching", "skin_rash", "itching_worse_at_night", "rash_between_fingers",
                "skin_peeling", "blister", "red_spots_over_body", "nodal_skin_eruptions",
                "dischromic_patches", "silver_like_dusting", "yellow_crust_ooze", "scurring",
                "blackheads", "pus_filled_pimples", "skin_ulcer", "bruising", "internal_itching",
                "dry_cracked_skin", "painful_pus_filled_lump", "warm_swollen_skin",
                "skin_tingling_or_burning_pain", "one_sided_rash", "excessive_hair_growth",
                "dark_patches_on_neck_or_armpits"
            })
        }),
        new("general", "Whole body", "extra", false, new[]
        {
            new BodySubArea("general", "Fever, tiredness & weakness", new[]
            {
                "high_fever", "mild_fever", "fatigue", "malaise", "lethargy", "chills", "shivering",
                "sweating", "night_sweats", "dehydration", "weight_loss", "weight_gain",
                "excessive_hunger", "excessive_thirst", "increased_appetite", "obesity",
                "irregular_sugar_level", "restlessness", "toxic_look_(typhos)", "sunken_eyes",
                "pale_skin", "yellowish_skin", "acute_liver_failure", "fluid_overload",
                "enlarged_thyroid", "family_history", "history_of_alcohol_consumption",
                "receiving_blood_transfusion", "receiving_unsterile_injections",
                "extra_marital_contacts", "slow_healing_wound",
                "dry_cracked_skin", "painful_pus_filled_lump", "warm_swollen_skin",
                "skin_tingling_or_burning_pain", "one_sided_rash", "excessive_hair_growth",
                "dark_patches_on_neck_or_armpits"
            })
        })
    };
}
