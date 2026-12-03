using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class NewAnimalBeHurt : MonoBehaviour, IBeHurt
{
    public float healthLimit;
    public float currentHealth;
    public float CurrentHealth { get => currentHealth; set => currentHealth = value; }
    public float GetHealthScore { get; set; }

    private float scoreMultiplier =1f;



    public float recoverySpeed;

    /// <summary>
    /// 最近一次由其他动物造成的伤害来源。环境伤害不会留下攻击者。
    /// </summary>
    public GameObject LastAttacker { get; private set; }
    public float LastDamageTime { get; private set; } = -999f;
    public float LastDamageAmount { get; private set; }

    private int damageSerial;
    private int attackerSerial = -1;

    public bool WasRecentlyAttacked(float windowSeconds)
    {
        return LastAttacker != null && Time.time - LastDamageTime <= windowSeconds;
    }

    /// <summary>
    /// 必须在紧接着的一次 BeHurt 之前调用，这次伤害才会记到该攻击者身上。
    /// </summary>
    public void SetLastAttacker(GameObject attacker)
    {
        LastAttacker = attacker;
        attackerSerial = damageSerial + 1;
    }

    public void BeHurt(float hurtValue)
    {
        if (hurtValue <= 0f)
        {
            return;
        }

        damageSerial++;
        if (attackerSerial != damageSerial)
        {
            LastAttacker = null;
        }

        attackerSerial = -1;
        LastDamageTime = Time.time;
        LastDamageAmount = hurtValue;
        currentHealth -= hurtValue;
        DamageFlashEffect.PlayOn(gameObject);
        if (currentHealth <= 0)
        {
            currentHealth = 0;
            IGetObjectClass objectClass = GetComponent<IGetObjectClass>();
            if (objectClass != null)
            {
                objectClass.Death();
            }
        }
    }

    // Start is called before the first frame update
    void Start()
    {

    }

    // Update is called once per frame
    void Update()
    {
        currentHealth += recoverySpeed * Time.deltaTime;
        if (currentHealth > healthLimit)
        {
            currentHealth = healthLimit;
        }

        GetHealthScore = currentHealth / healthLimit * scoreMultiplier;


        // //test
        // if (Input.GetKeyDown(KeyCode.A))
        // {
        //     BeHurt(10);
        // }
    }
}
