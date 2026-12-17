using System;
using UnityEngine;

// 植物现在受不受环境影响？这里只读游戏里的状态，给 Narrator 用。
internal struct S_LLM_PlantReaction
{
    private const float MinDeviationChange = 0.1f;

    public string Species { get; private set; }
    public float Deviation { get; private set; }
    public float Priority { get; private set; }
    public bool IsStressed => StressTier(Deviation) > 0;

    private int factor;
    private bool belowPreference;
    private bool isGrowing;
    private bool canTakeDamage;
    private bool factorOnlyChange;
    private bool factorCloserToPreference;
    private float previousDeviation;

    public static S_LLM_PlantReaction Observe(SimpleGrowth plant, string species, bool isGrowing, bool canTakeDamage,
        EnvironmentalData current, EnvironmentalData? previous)
    {
        Vector3 preferences = new Vector3(plant.PreferredTemperature, plant.PreferredHumidity, plant.PreferredSunlight);
        Vector3 values = new Vector3(current.temperature, current.humidity, current.sunshine);
        Vector3 deviations = GetDeviations(values, preferences);
        int currentFactor = LargestDeviation(deviations);
        float now = deviations[currentFactor];

        // 第一轮没有上次的数据，就先用现在的值，不说环境变了。
        EnvironmentalData prior = previous ?? current;
        Vector3 priorValues = new Vector3(prior.temperature, prior.humidity, prior.sunshine);
        Vector3 priorDeviations = GetDeviations(priorValues, preferences);
        int priorFactor = LargestDeviation(priorDeviations);
        float before = priorDeviations[priorFactor];
        int tierChange = Math.Abs(StressTier(now) - StressTier(before));
        float change = Mathf.Abs(now - before);
        bool overallChange = tierChange > 0 || change >= MinDeviationChange;
        Vector3 factorChanges = deviations - priorDeviations;
        int changedFactor = LargestDeviation(new Vector3(
            Mathf.Abs(factorChanges.x), Mathf.Abs(factorChanges.y), Mathf.Abs(factorChanges.z)));
        float factorChange = Mathf.Abs(factorChanges[changedFactor]);
        bool factorOnlyChange = !overallChange && factorChange >= MinDeviationChange;

        int factorToTalkAbout = currentFactor;
        if (factorOnlyChange)
        {
            factorToTalkAbout = changedFactor;
        }
        else if (overallChange && now < before)
        {
            // 好转时，先看之前是哪个条件让它最难受。
            factorToTalkAbout = priorFactor;
        }

        // 跨过游戏的 stress threshold，比单项变化更值得讲。
        float priority = 0f;
        if (overallChange)
        {
            priority = 1f + tierChange * 2f + Mathf.Clamp01(change);
        }
        else if (factorOnlyChange)
        {
            priority = Mathf.Clamp01(factorChange);
        }

        return new S_LLM_PlantReaction
        {
            Species = species,
            factor = factorToTalkAbout,
            belowPreference = values[factorToTalkAbout] < preferences[factorToTalkAbout],
            isGrowing = isGrowing,
            canTakeDamage = canTakeDamage,
            factorOnlyChange = factorOnlyChange,
            factorCloserToPreference = factorChanges[factorToTalkAbout] < 0f,
            previousDeviation = before,
            Deviation = now,
            Priority = priority
        };
    }

    public string DescribeImpact(bool changing)
    {
        int tier = StressTier(Deviation);
        if (changing && (factorOnlyChange || tier == 0 && StressTier(previousDeviation) == 0))
        {
            string factorName = factor == 0 ? "temperature" : factor == 1 ? "humidity" : "light";
            string direction = factorCloserToPreference ? "closer to" : "farther from";
            return $"The {factorName} around the {Species} has moved {direction} what it prefers.";
        }
        if (changing && Deviation < previousDeviation)
        {
            if (tier == 0 && StressTier(previousDeviation) > 0)
                return $"Conditions around the {Species} have returned to a tolerable range.";
            return $"The {Species}'s surroundings have moved closer to its preferred conditions.";
        }
        string condition = DescribeCondition();
        if (tier == 2 && canTakeDamage)
            return $"The {Species} faces damaging conditions from {condition}.";
        if (tier > 0)
            return isGrowing ? $"The {Species}'s growth is slowed by {condition}." : $"The {Species} is stressed by {condition}.";
        return $"Conditions around the {Species} have changed.";
    }

    public string DescribeCondition()
    {
        return factor switch
        {
            0 => belowPreference ? "cold air" : "hot air",
            1 => belowPreference ? "dry air" : "damp air",
            _ => belowPreference ? "dim light" : "bright light"
        };
    }

    private static Vector3 GetDeviations(Vector3 values, Vector3 preferences)
    {
        return new Vector3(
            EnvironmentPreferenceUtility.GetRelativeDeviation(values.x, preferences.x),
            EnvironmentPreferenceUtility.GetRelativeDeviation(values.y, preferences.y),
            EnvironmentPreferenceUtility.GetRelativeDeviation(values.z, preferences.z));
    }

    private static int LargestDeviation(Vector3 d)
    {
        if (d.x >= d.y && d.x >= d.z) return 0;
        return d.y >= d.z ? 1 : 2;
    }

    private static int StressTier(float deviation)
    {
        if (EnvironmentPreferenceUtility.IsLethal(deviation)) return 2;
        return deviation >= EnvironmentPreferenceUtility.HalfPenaltyDeviation ? 1 : 0;
    }
}
