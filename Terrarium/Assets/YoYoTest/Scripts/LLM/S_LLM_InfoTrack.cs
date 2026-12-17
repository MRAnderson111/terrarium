using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Scene registry：跟踪生物和近期事件，不参与提示词或模型调用。</summary>
internal sealed class S_LLM_InfoTrack
{
    public readonly struct RecentEvents
    {
        public readonly int Arrivals;
        public readonly int Deaths;
        public readonly string LatestArrival;
        public readonly string LatestDeath;
        public readonly string LatestDeathConditions;

        public RecentEvents(int arrivals, int deaths, string latestArrival, string latestDeath, string latestDeathConditions)
        {
            Arrivals = arrivals;
            Deaths = deaths;
            LatestArrival = latestArrival;
            LatestDeath = latestDeath;
            LatestDeathConditions = latestDeathConditions;
        }
    }

    private readonly Dictionary<MonoBehaviour, IGetObjectClass> organisms = new();
    private readonly List<MonoBehaviour> destroyedOrganisms = new();
    private GameObject sceneOwner;
    private int arrivals;
    private int deaths;
    private string latestArrival;
    private string latestDeath;
    private string latestDeathConditions;

    public void StartTracking(GameObject owner)
    {
        sceneOwner = owner;
        organisms.Clear();
        // Initial scan 只做一次；购买、繁殖和死亡后续由事件更新。
        foreach (MonoBehaviour behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (behaviour is IGetObjectClass organism) Register(organism);
        }
        Events.OnCreateObject.AddListener(OnOrganismCreated);
        Events.OnDestroyObject.AddListener(OnOrganismDied);
    }

    public void StopTracking()
    {
        Events.OnCreateObject.RemoveListener(OnOrganismCreated);
        Events.OnDestroyObject.RemoveListener(OnOrganismDied);
    }

    public IEnumerable<KeyValuePair<MonoBehaviour, IGetObjectClass>> ActiveEntries()
    {
        destroyedOrganisms.Clear();
        foreach (var entry in organisms)
        {
            MonoBehaviour behaviour = entry.Key;
            // Unity destroyed objects compare equal to null；仍用原引用移除字典键。
            if (behaviour == null) destroyedOrganisms.Add(behaviour);
            else if (behaviour.isActiveAndEnabled && behaviour.gameObject.scene == sceneOwner.scene)
                yield return entry;
        }
        foreach (MonoBehaviour destroyed in destroyedOrganisms)
        {
            organisms.Remove(destroyed);
        }
    }

    public RecentEvents CaptureEvents() => new RecentEvents(arrivals, deaths, latestArrival, latestDeath, latestDeathConditions);

    public void ConsumeEvents(RecentEvents reported)
    {
        // Acknowledge only this snapshot；推理期间发生的新事件留给下一轮。
        arrivals -= reported.Arrivals;
        deaths -= reported.Deaths;
    }

    private bool Register(IGetObjectClass organism)
    {
        return organism is MonoBehaviour behaviour && behaviour != null &&
            behaviour.gameObject.scene == sceneOwner.scene &&
            (organism.BigClass == "Plant" || organism.BigClass == "Animal" || organism.BigClass == "Killer") &&
            organisms.TryAdd(behaviour, organism);
    }

    private void OnOrganismCreated(IGetObjectClass organism)
    {
        if (Register(organism))
        {
            arrivals++;
            latestArrival = DescribeSpecies(organism);
        }
    }

    private void OnOrganismDied(IGetObjectClass organism)
    {
        if (organism is not MonoBehaviour behaviour || !organisms.Remove(behaviour)) return;

        deaths++;
        latestDeath = DescribeSpecies(organism);
        latestDeathConditions = null;
        if (organism.BigClass != "Plant" || !behaviour.TryGetComponent(out SimpleGrowth plant) ||
            !plant.isActiveAndEnabled) return;

        var environment = EnvironmentPreferenceUtility.GetCurrentEnvironment();
        var reaction = S_LLM_PlantReaction.Observe(plant, latestDeath, false, false, environment, null);
        // Capture at death：下轮汇总时，环境滑块可能已经变了。
        if (reaction.IsStressed)
            latestDeathConditions = reaction.DescribeCondition();
    }

    public static string DescribeSpecies(IGetObjectClass organism)
    {
        if (organism == null) return "unknown";
        // Use the shop/prefab name；SmallClass 是玩法分类，Frog 的值可能是 Spider。
        string name = organism is MonoBehaviour behaviour && behaviour != null ? behaviour.name : organism.SmallClass;
        if (string.IsNullOrWhiteSpace(name)) name = organism.BigClass ?? string.Empty;
        if (name.EndsWith("(Clone)", StringComparison.Ordinal))
            name = name.Substring(0, name.Length - "(Clone)".Length);
        int suffix = name.LastIndexOf(" (", StringComparison.Ordinal);
        if (suffix > 0 && name.EndsWith(")", StringComparison.Ordinal) &&
            int.TryParse(name.AsSpan(suffix + 2, name.Length - suffix - 3), out _))
        {
            name = name.Substring(0, suffix);
        }
        if (string.IsNullOrWhiteSpace(name)) return "unknown";
        name = name.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return name.Length <= 24 ? name : name.Substring(0, 24);
    }
}
