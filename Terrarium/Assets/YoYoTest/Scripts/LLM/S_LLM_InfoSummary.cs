using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

/// <summary>Prompt builder：把一轮场景观察压缩成一次请求需要的事实。</summary>
internal sealed class S_LLM_InfoSummary
{
    public readonly struct Round
    {
        public readonly string Prompt;
        public readonly string PlantSpecies;
        public readonly string PlantFallback;
        public readonly EnvironmentalData Environment;
        public readonly S_LLM_InfoTrack.RecentEvents Events;

        public Round(string prompt, EnvironmentalData environment, S_LLM_InfoTrack.RecentEvents events,
            string plantSpecies = null, string plantFallback = null)
        {
            Prompt = prompt;
            PlantSpecies = plantSpecies;
            PlantFallback = plantFallback;
            Environment = environment;
            Events = events;
        }
    }

    private const int MaxSpeciesNames = 6;
    private readonly Dictionary<string, int> speciesCounts = new();
    private readonly S_LLM_AnimalReaction animals = new();
    private EnvironmentalData? lastPlantEnvironment;

    public void ResetEnvironment() => lastPlantEnvironment = null;

    public Round Build(S_LLM_InfoTrack registry, EnvironmentalData env)
    {
        var events = registry.CaptureEvents();
        speciesCounts.Clear();
        animals.BeginRound();
        int plants = 0, growing = 0, weakPlants = 0;
        string growingPlant = null, weakPlant = null;
        S_LLM_PlantReaction changedPlant = default;
        S_LLM_PlantReaction stressedPlant = default;

        foreach (var entry in registry.ActiveEntries())
        {
            MonoBehaviour behaviour = entry.Key;
            IGetObjectClass organism = entry.Value;
            string species = S_LLM_InfoTrack.DescribeSpecies(organism);
            speciesCounts.TryGetValue(species, out int count);
            speciesCounts[species] = count + 1;
            IBeHurt health = behaviour.GetComponent<IBeHurt>();
            bool weak = health != null && health.GetHealthScore < 0.3f;

            if (organism.BigClass != "Plant")
            {
                animals.Add(behaviour, species, weak, organism.BigClass == "Killer");
                continue;
            }

            plants++;
            if (weak)
            {
                weakPlants++;
                weakPlant ??= species;
            }
            bool isGrowing = behaviour.TryGetComponent(out IGrowth growth) &&
                             growth.IsSpeedSet && growth.GrowthProgress < 100f;
            if (isGrowing)
            {
                growing++;
                growingPlant ??= species;
            }
            if (behaviour.TryGetComponent(out SimpleGrowth plant) && plant.isActiveAndEnabled)
            {
                var reaction = S_LLM_PlantReaction.Observe(plant, species, isGrowing,
                    health != null && health.CurrentHealth > 0f, env, lastPlantEnvironment);
                if (reaction.Priority > changedPlant.Priority) changedPlant = reaction;
                if (reaction.IsStressed && (stressedPlant.Species == null || reaction.Deviation > stressedPlant.Deviation))
                    stressedPlant = reaction;
            }
        }

        if (plants == 0 && animals.Count == 0 && events.Arrivals == 0 && events.Deaths == 0)
            return default;

        if (changedPlant.Species != null)
        {
            // A plant-focused round 替换普通汇总，不增加请求；近期事件留到普通轮次。
            string fallback = changedPlant.DescribeImpact(true);
            return new Round("Narrate this plant's response to the changing environment: " + fallback,
                env, events, changedPlant.Species, fallback);
        }

        var sb = new StringBuilder(512);
        sb.Append("Time ").Append(DTimeManager.Instance.FormattedTime)
            .Append(" (24h); normalized temperature ").Append(env.temperature.ToString("0.0", CultureInfo.InvariantCulture))
            .Append(", humidity ").Append(env.humidity.ToString("0.0", CultureInfo.InvariantCulture))
            .Append(", light ").AppendLine(env.sunshine.ToString("0.0", CultureInfo.InvariantCulture));
        sb.Append("Plants: ").Append(plants).Append("; growing: ").Append(growing).Append("; weakened: ").AppendLine(weakPlants.ToString());
        animals.AppendTotals(sb);
        AppendPopulation(sb);
        AppendEvents(sb, events);

        if (stressedPlant.Species != null)
            sb.Append("Observed plant response: ").AppendLine(stressedPlant.DescribeImpact(false));
        else if (weakPlant != null)
            sb.Append("Observed: a weakened ").AppendLine(weakPlant);
        else if (growingPlant != null)
            sb.Append("Observed: a growing ").AppendLine(growingPlant);
        animals.AppendSpotlights(sb);
        return new Round(sb.ToString(), env, events);
    }

    public void RecordDisplayed(Round round, S_LLM_InfoTrack registry)
    {
        // Only commit on display；旧请求被取消或模型没返回正文时，不丢掉待报道内容。
        if (round.PlantSpecies != null)
        {
            lastPlantEnvironment = round.Environment;
            return;
        }
        lastPlantEnvironment ??= round.Environment;
        registry.ConsumeEvents(round.Events);
    }

    private void AppendPopulation(StringBuilder sb)
    {
        sb.Append("Population by species: ");
        int shown = 0;
        foreach (var entry in speciesCounts)
        {
            if (shown == MaxSpeciesNames) break;
            if (shown++ > 0) sb.Append(", ");
            sb.Append(entry.Key).Append(' ').Append(entry.Value);
        }
        if (shown == 0) sb.Append("none");
        if (speciesCounts.Count > shown) sb.Append(" plus ").Append(speciesCounts.Count - shown).Append(" other species");
        sb.AppendLine();
    }

    private static void AppendEvents(StringBuilder sb, S_LLM_InfoTrack.RecentEvents events)
    {
        if (events.Arrivals > 0)
            sb.Append("Recent arrivals: ").Append(events.Arrivals).Append("; latest: ").AppendLine(events.LatestArrival);
        if (events.Deaths > 0)
        {
            sb.Append("Recent deaths: ").Append(events.Deaths).Append("; latest: ").AppendLine(events.LatestDeath);
            // Environmental context 不是死亡原因，不把同时发生写成因果。
            if (events.LatestDeathConditions != null)
                sb.Append("The ").Append(events.LatestDeath).Append(" faced ").Append(events.LatestDeathConditions)
                    .AppendLine(" at the time of its death; the cause is unknown.");
        }
    }
}
