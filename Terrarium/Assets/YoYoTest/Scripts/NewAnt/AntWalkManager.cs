using UnityEngine;

[DefaultExecutionOrder(-40)]
public class AntWalkManager : MonoBehaviour, INewAntWalk
{
    private const string AnimalClass = "Animal";
    private const string KillerClass = "Killer";

    [Header("Walk Settings")]
    [SerializeField] private float walkRadius = 1f; // 散步半径
    [SerializeField] private float arrivalDistance = 0.1f; // 到达判定距离

    [Header("Flee From Killer")]
    [Tooltip("Big Class 为 Animal 时，这个半径内出现 Killer 就会逃离。")]
    [SerializeField, Min(0.2f)] private float killerDetectRadius = 4f;
    
    // 散步相关变量
    private Vector3 walkTargetPosition; // 散步目标位置
    private bool isWalking = false; // 是否正在散步
 
    
    // 引用蚂蚁实例
    private INewAnt ant;
    private NewAntTest animalState;
    
    // 引用导航移动组件
    private AnimalNavMove navMove;
    private readonly Collider[] nearbyColliders = new Collider[32];

    public void Start()
    {
        animalState = GetComponent<NewAntTest>();
    }

    private void Update()
    {
        TryFleeFromNearbyKiller();
    }

    /// <summary>
    /// Animal 发现检测半径内的 Killer 时，朝远离它的方向逃跑。
    /// </summary>
    private void TryFleeFromNearbyKiller()
    {
        animalState ??= GetComponent<NewAntTest>();
        if (animalState == null || animalState.BigClass != AnimalClass)
        {
            return;
        }

        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, killerDetectRadius, nearbyColliders);
        GameObject nearestKiller = null;
        float nearestDistance = killerDetectRadius;

        for (int i = 0; i < hitCount; i++)
        {
            Collider hit = nearbyColliders[i];
            if (hit == null || !TryGetObjectClass(hit, out GameObject root, out IGetObjectClass objectClass))
            {
                continue;
            }

            if (root == gameObject || objectClass.BigClass != KillerClass)
            {
                continue;
            }

            float distance = Vector3.Distance(transform.position, root.transform.position);
            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearestKiller = root;
            }
        }

        if (nearestKiller != null)
        {
            animalState.FleeFrom(nearestKiller.transform.position);
        }
    }

    private static bool TryGetObjectClass(Collider hit, out GameObject root, out IGetObjectClass objectClass)
    {
        Transform current = hit.attachedRigidbody != null
            ? hit.attachedRigidbody.transform
            : hit.transform;

        while (current != null)
        {
            objectClass = current.GetComponent<IGetObjectClass>();
            if (objectClass != null)
            {
                root = current.gameObject;
                return true;
            }

            current = current.parent;
        }

        root = null;
        objectClass = null;
        return false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, killerDetectRadius);
    }
    /// <summary>
    /// 开始散步
    /// </summary>
    /// <param name="antInstance">蚂蚁实例</param>
    public void StartWalking(INewAnt antInstance)
    {
        ant = antInstance;
        // 获取导航移动组件
        navMove = ant.GetGameObject().GetComponent<AnimalNavMove>();
        isWalking = true;
        
        // 生成随机目标位置
        walkTargetPosition = GetRandomWalkPosition();

        //同步状态到animator
    }
    
    /// <summary>
    /// 停止散步
    /// </summary>
    public void StopWalking()
    {
        isWalking = false;
        
    }

    /// <summary>
    /// 获取随机散步位置
    /// </summary>
    /// <returns>随机位置</returns>
    private Vector3 GetRandomWalkPosition()
    {
        // 在当前位置周围随机半径内生成目标位置
        Vector3 randomDirection = Random.insideUnitSphere * walkRadius;
        randomDirection.y = 0; // 保持Y轴为0，确保在平面上移动
        
        return ant.GetGameObject().transform.position + randomDirection;
    }
    
    /// <summary>
    /// 更新散步状态
    /// </summary>
    public void UpdateWalking()
    {
        if (!isWalking || ant == null)
            return;
            
        // 检查是否到达目标位置
        if (Vector3.Distance(ant.GetGameObject().transform.position, walkTargetPosition) < arrivalDistance)
        {
            // 到达目标位置，生成新的目标位置
            walkTargetPosition = GetRandomWalkPosition();
        }
        else
        {
            // 向目标位置移动
            navMove.SetTarget(walkTargetPosition);
        }
    }
    
    /// <summary>
    /// 是否正在散步
    /// </summary>
    public bool IsWalking => isWalking;
}