using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 挂在动物身上，记录自己和其他动物的关系。
/// 中立不做特殊行为；同 Big Class 相处够久变为友好；被攻击或食物被抢则变为敌对并反击。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
public class S_AntRelationship : MonoBehaviour
{
    public enum RelationshipLevel
    {
        Neutral,
        Friendly,
        Hostile
    }

    private sealed class RelationRecord
    {
        public GameObject Target;
        public string DisplayName;
        public string BigClass;
        public RelationshipLevel Level;
        public float TogetherTime;
    }

    [Header("Friendly")]
    [Tooltip("同 Big Class 彼此靠近时，累计相处达到该秒数后变为友好。")]
    [SerializeField, Min(1f)] private float friendlyDuration = 45f;
    [Tooltip("视为生活在一起的距离。")]
    [SerializeField, Min(0.2f)] private float togetherRadius = 3f;

    [Header("Hostile")]
    [Tooltip("只追击这个距离内的敌对目标。")]
    [SerializeField, Min(0.5f)] private float chaseRadius = 8f;
    [Tooltip("进入这个距离后开始造成伤害。")]
    [SerializeField, Min(0.1f)] private float attackRange = 0.8f;
    [SerializeField, Min(0f)] private float attackDamagePerSecond = 10f;
    [Tooltip("最近一次受击仍算作被攻击的时间窗口。")]
    [SerializeField, Min(0.05f)] private float recentAttackWindow = 0.5f;

    [Header("Scan")]
    [SerializeField, Min(0.1f)] private float scanInterval = 0.4f;

    private readonly Dictionary<int, RelationRecord> relations = new Dictionary<int, RelationRecord>();
    private readonly List<NewAntTest> nearbyAnimals = new List<NewAntTest>();
    private readonly List<int> staleIds = new List<int>();

    private NewAntTest self;
    private NewAnimalBeHurt beHurt;
    private AntNeedsManager plantNeeds;
    private AntKillerNeedsManager killerNeeds;
    private AnimalNavMove navMove;
    private INewAntWalk walkManager;
    private INewAntHome homeManager;
    private float nextScanTime;

    public bool IsAttacking { get; private set; }
    public GameObject AttackTarget { get; private set; }
    public string BigClass => self != null ? self.BigClass : string.Empty;

    private void Awake()
    {
        self = GetComponent<NewAntTest>();
        beHurt = GetComponent<NewAnimalBeHurt>();
        plantNeeds = GetComponent<AntNeedsManager>();
        killerNeeds = GetComponent<AntKillerNeedsManager>();
        navMove = GetComponent<AnimalNavMove>();
        walkManager = GetComponent<INewAntWalk>();
        homeManager = GetComponent<INewAntHome>();

        if (self == null)
        {
            Debug.LogWarning($"{nameof(S_AntRelationship)} on {name} 缺少 {nameof(NewAntTest)}，无法读取 Big Class。", this);
        }
    }

    private void Update()
    {
        if (self == null)
        {
            return;
        }

        if (Time.time >= nextScanTime)
        {
            RefreshAnimals();
            nextScanTime = Time.time + scanInterval;
        }

        UpdateRelationships(Time.deltaTime);
        UpdateAttack();
    }

    private void LateUpdate()
    {
        if (!IsAttacking || AttackTarget == null || self.IsFleeing)
        {
            return;
        }

        navMove ??= GetComponent<AnimalNavMove>();
        if (navMove == null)
        {
            return;
        }

        float distance = Vector3.Distance(transform.position, AttackTarget.transform.position);
        if (distance <= attackRange)
        {
            navMove.StopMoving();
            navMove.PlayEatingAnimation();
            DamageTarget(AttackTarget);
            return;
        }

        navMove.SetTarget(AttackTarget.transform.position);
    }

    public RelationshipLevel GetRelationship(GameObject target)
    {
        if (target == null)
        {
            return RelationshipLevel.Neutral;
        }

        return relations.TryGetValue(target.GetInstanceID(), out RelationRecord record)
            ? record.Level
            : RelationshipLevel.Neutral;
    }

    /// <summary>
    /// 给 LLM 的关系摘要。敌对和友好会点名，中立只报数量。
    /// </summary>
    public string BuildExpressionSnapshot()
    {
        StringBuilder builder = new StringBuilder(256);
        builder.AppendLine("Relationships:");

        int neutralCount = 0;
        bool namedAny = false;
        foreach (RelationRecord record in relations.Values)
        {
            if (record.Target == null)
            {
                continue;
            }

            if (record.Level == RelationshipLevel.Neutral)
            {
                neutralCount++;
                continue;
            }

            namedAny = true;
            builder.Append("- ").Append(record.Level)
                .Append(" toward ").Append(record.DisplayName);
            if (!string.IsNullOrEmpty(record.BigClass))
            {
                builder.Append(" (").Append(record.BigClass).Append(')');
            }

            builder.AppendLine();
        }

        if (neutralCount > 0)
        {
            builder.Append("- Neutral toward ").Append(neutralCount)
                .AppendLine(neutralCount == 1 ? " animal" : " animals");
        }

        if (!namedAny && neutralCount == 0)
        {
            builder.AppendLine("- none");
        }

        if (IsAttacking && AttackTarget != null)
        {
            builder.Append("- Currently attacking: ").AppendLine(AttackTarget.name);
        }

        return builder.ToString();
    }

    private void RefreshAnimals()
    {
        nearbyAnimals.Clear();
        NewAntTest[] animals = FindObjectsOfType<NewAntTest>();
        for (int i = 0; i < animals.Length; i++)
        {
            NewAntTest other = animals[i];
            if (other == null || other == self || !other.gameObject.activeInHierarchy)
            {
                continue;
            }

            nearbyAnimals.Add(other);
        }
    }

    private void UpdateRelationships(float deltaTime)
    {
        staleIds.Clear();
        foreach (KeyValuePair<int, RelationRecord> pair in relations)
        {
            if (pair.Value.Target == null)
            {
                staleIds.Add(pair.Key);
            }
        }

        for (int i = 0; i < staleIds.Count; i++)
        {
            relations.Remove(staleIds[i]);
        }

        for (int i = 0; i < nearbyAnimals.Count; i++)
        {
            NewAntTest other = nearbyAnimals[i];
            if (other == null)
            {
                continue;
            }

            RelationRecord record = GetOrCreate(other.gameObject, other.BigClass);
            if (record.Level != RelationshipLevel.Hostile && IsSameBigClass(other.BigClass))
            {
                float distance = Vector3.Distance(transform.position, other.transform.position);
                if (distance <= togetherRadius)
                {
                    record.TogetherTime += deltaTime;
                    if (record.TogetherTime >= friendlyDuration)
                    {
                        record.Level = RelationshipLevel.Friendly;
                    }
                }
            }

            if (IsStealingMyFood(other.gameObject))
            {
                record.Level = RelationshipLevel.Hostile;
            }
        }

        if (beHurt != null && beHurt.WasRecentlyAttacked(recentAttackWindow))
        {
            GameObject attacker = beHurt.LastAttacker;
            if (attacker != null && attacker != gameObject)
            {
                string attackerClass = ReadBigClass(attacker);
                GetOrCreate(attacker, attackerClass).Level = RelationshipLevel.Hostile;
            }
        }
    }

    private void UpdateAttack()
    {
        if (self.IsFleeing)
        {
            StopAttack();
            return;
        }

        GameObject target = FindChaseTarget();
        if (target == null)
        {
            StopAttack();
            return;
        }

        if (!IsAttacking)
        {
            walkManager?.StopWalking();
            if (self.isInHome && homeManager != null)
            {
                homeManager.LeaveHome(self, self.SetInHome);
            }
        }

        IsAttacking = true;
        AttackTarget = target;
    }

    private GameObject FindChaseTarget()
    {
        GameObject nearest = null;
        float nearestDistance = chaseRadius;
        foreach (RelationRecord record in relations.Values)
        {
            if (record.Level != RelationshipLevel.Hostile || record.Target == null)
            {
                continue;
            }

            // Animal 对 Killer 只逃跑，不追回去打。逃跑由 AntWalkManager 负责。
            if (self.BigClass == "Animal" && record.BigClass == "Killer")
            {
                continue;
            }

            float distance = Vector3.Distance(transform.position, record.Target.transform.position);
            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearest = record.Target;
            }
        }

        return nearest;
    }

    private void StopAttack()
    {
        if (IsAttacking)
        {
            navMove?.StopEatingAnimation();
        }

        IsAttacking = false;
        AttackTarget = null;
    }

    private void DamageTarget(GameObject target)
    {
        float damage = attackDamagePerSecond * Time.deltaTime;
        NewAnimalBeHurt targetHurt = target.GetComponent<NewAnimalBeHurt>();
        if (targetHurt != null)
        {
            targetHurt.SetLastAttacker(gameObject);
            targetHurt.BeHurt(damage);
            return;
        }

        IBeHurt genericHurt = target.GetComponent<IBeHurt>();
        genericHurt?.BeHurt(damage);
    }

    private bool IsStealingMyFood(GameObject other)
    {
        GameObject myFood = CurrentFoodTarget();
        if (myFood == null || other == null)
        {
            return false;
        }

        AntNeedsManager otherNeeds = other.GetComponent<AntNeedsManager>();
        if (otherNeeds != null && otherNeeds.FoodTarget == myFood && otherNeeds.IsTouchFoodTarget)
        {
            return true;
        }

        AntKillerNeedsManager otherKillerNeeds = other.GetComponent<AntKillerNeedsManager>();
        return otherKillerNeeds != null
            && otherKillerNeeds.FoodTarget == myFood
            && otherKillerNeeds.IsTouchFoodTarget;
    }

    private GameObject CurrentFoodTarget()
    {
        if (plantNeeds != null && plantNeeds.FoodTarget != null)
        {
            return plantNeeds.FoodTarget;
        }

        return killerNeeds != null ? killerNeeds.FoodTarget : null;
    }

    private RelationRecord GetOrCreate(GameObject target, string bigClass)
    {
        int id = target.GetInstanceID();
        if (!relations.TryGetValue(id, out RelationRecord record))
        {
            record = new RelationRecord
            {
                Target = target,
                DisplayName = target.name,
                BigClass = bigClass,
                Level = RelationshipLevel.Neutral
            };
            relations[id] = record;
            return record;
        }

        record.Target = target;
        record.DisplayName = target.name;
        if (!string.IsNullOrEmpty(bigClass))
        {
            record.BigClass = bigClass;
        }

        return record;
    }

    private bool IsSameBigClass(string otherBigClass)
    {
        return !string.IsNullOrEmpty(self.BigClass)
            && string.Equals(self.BigClass, otherBigClass, StringComparison.Ordinal);
    }

    private static string ReadBigClass(GameObject target)
    {
        NewAntTest otherAnimal = target.GetComponent<NewAntTest>();
        if (otherAnimal != null)
        {
            return otherAnimal.BigClass;
        }

        IGetObjectClass objectClass = target.GetComponent<IGetObjectClass>();
        return objectClass != null ? objectClass.BigClass : string.Empty;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.8f, 0.4f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, togetherRadius);
        Gizmos.color = new Color(0.9f, 0.2f, 0.2f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, chaseRadius);
    }
}
