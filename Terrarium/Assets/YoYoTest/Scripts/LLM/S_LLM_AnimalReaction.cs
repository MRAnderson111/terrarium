using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>Animal observations：统计当前行为，并轮流选出旁白里的动物主角。</summary>
internal sealed class S_LLM_AnimalReaction
{
    // Enum order doubles as spotlight priority；逃离和追击优先于日常活动。
    private enum Activity { Active, LookingForWater, SeekingFood, Sleeping, Feeding, PursuingRival, Fleeing }

    private struct Observation
    {
        public string Species;
        public Activity Activity;
        public GameObject Target;
        public bool IsYoung;
        public bool IsWeak;
        public S_AntRelationship Relationship;
    }

    private readonly List<Observation> observations = new();
    private int spotlightIndex;
    private int predators;
    private int fleeing;
    private int pursuing;
    private int feeding;
    private int sleeping;

    public int Count => observations.Count;

    public void BeginRound()
    {
        observations.Clear();
        predators = fleeing = pursuing = feeding = sleeping = 0;
    }

    public void Add(MonoBehaviour behaviour, string species, bool weak, bool isPredator)
    {
        if (isPredator) predators++;
        Observation observation = Observe(behaviour, species, weak);
        observations.Add(observation);
        switch (observation.Activity)
        {
            case Activity.Fleeing: fleeing++; break;
            case Activity.PursuingRival: pursuing++; break;
            case Activity.Feeding: feeding++; break;
            case Activity.Sleeping: sleeping++; break;
        }
    }

    public void AppendTotals(StringBuilder sb)
    {
        sb.Append("Animals: ").Append(Count).Append("; predators: ").Append(predators)
            .Append("; fleeing: ").Append(fleeing).Append("; pursuing rivals: ").Append(pursuing)
            .Append("; feeding: ").Append(feeding).Append("; sleeping: ").AppendLine(sleeping.ToString());
    }

    public void AppendSpotlights(StringBuilder sb)
    {
        if (Count == 0)
        {
            return;
        }

        // 每轮轮到一只，下轮从下一只开始。到了列表末尾就从头来。
        int nextAnimal = spotlightIndex % Count;
        spotlightIndex = (nextAnimal + 1) % Count;

        // 另外挑一只正在做比较明显的事，比如有动物在逃跑。
        int mainAnimal = nextAnimal;
        for (int i = 0; i < Count; i++)
        {
            if (observations[i].Activity > observations[mainAnimal].Activity)
            {
                mainAnimal = i;
            }
        }
        AppendObservation(sb, observations[mainAnimal]);

        if (Count > 1)
        {
            // Same animal? 跳到下一只，免得一句话里重复提它。
            if (nextAnimal == mainAnimal)
            {
                nextAnimal = (nextAnimal + 1) % Count;
            }
            AppendObservation(sb, observations[nextAnimal]);
        }
    }

    private static Observation Observe(MonoBehaviour behaviour, string species, bool weak)
    {
        var animal = behaviour.GetComponent<NewAntTest>();
        var relationship = behaviour.GetComponent<S_AntRelationship>();
        var needs = behaviour.GetComponent<INewAntNeeds>();
        var observation = new Observation
        {
            Species = species,
            IsYoung = animal != null && !animal.isAdult,
            IsWeak = weak,
            Relationship = relationship
        };
        if (animal != null && animal.IsFleeing)
        {
            observation.Activity = Activity.Fleeing;
        }
        else if (relationship != null && relationship.isActiveAndEnabled &&
                 relationship.IsAttacking && relationship.AttackTarget != null)
        {
            observation.Activity = Activity.PursuingRival;
            observation.Target = relationship.AttackTarget;
        }
        else if (animal != null && animal.isSleeping)
        {
            observation.Activity = Activity.Sleeping;
        }
        else if (needs != null && !needs.IsDrinkWater)
        {
            observation.Activity = Activity.LookingForWater;
        }
        else if (needs != null && !needs.IsFull && needs.FoodTarget != null)
        {
            observation.Activity = needs.IsTouchFoodTarget ? Activity.Feeding : Activity.SeekingFood;
            observation.Target = needs.FoodTarget;
        }

        return observation;
    }

    private static void AppendObservation(StringBuilder sb, Observation observation)
    {
        sb.Append("Observed: ");
        if (observation.IsYoung) sb.Append("young ");
        sb.Append(observation.Species).Append(" is ").Append(observation.Activity switch
        {
            Activity.Fleeing => "fleeing",
            Activity.PursuingRival => "pursuing a hostile animal",
            Activity.Feeding => "feeding",
            Activity.Sleeping => "sleeping",
            Activity.SeekingFood => "seeking food",
            Activity.LookingForWater => "in need of water",
            _ => "present"
        });
        if (observation.Target != null)
            sb.Append("; target: ").Append(S_LLM_InfoTrack.DescribeSpecies(observation.Target.GetComponent<IGetObjectClass>()));
        if (observation.IsWeak) sb.Append("; weakened");
        if (observation.Relationship != null && observation.Relationship.isActiveAndEnabled)
        {
            observation.Relationship.GetRelationshipCounts(out int friendly, out int hostile);
            if (friendly > 0) sb.Append("; friendly to ").Append(friendly);
            if (hostile > 0) sb.Append("; hostile to ").Append(hostile);
        }
        sb.AppendLine();
    }
}
