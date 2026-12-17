using System;
using System.Collections;
using System.Threading.Tasks;
using LLMUnity;
using TMPro;
using UnityEngine;

/// <summary>Scene entry point：调度唯一的旁白请求，并把正文交给现有 TMP UI。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(LLMAgent))]
public class S_LLMAgentExpression : MonoBehaviour
{
    [SerializeField] private TMP_Text narrationText;
    [SerializeField, Min(0.5f)] private float narrationIntervalSeconds = 6f;
    [SerializeField, Min(8)] private int maxNarrationChars = 110;
    [SerializeField, Min(8)] private int maxPredictTokens = 32;

    private readonly S_LLM_InfoTrack organisms = new();
    private readonly S_LLM_InfoSummary sceneSnapshot = new();

    private LLMAgent llmAgent;
    private Coroutine narrationLoop;
    private Task pendingNarration;
    private int narrationVersion;

    private void Awake()
    {
        llmAgent = GetComponent<LLMAgent>();
        if (narrationText == null)
        {
            narrationText = GameObject.Find("T_AnimalThought")?.GetComponent<TMP_Text>();
        }
    }

    private void OnEnable()
    {
        if (llmAgent == null || narrationText == null)
        {
            Debug.LogWarning($"{nameof(S_LLMAgentExpression)} requires an LLMAgent and narration text.", this);
            return;
        }

        if (llmAgent.numPredict < 0 || llmAgent.numPredict > maxPredictTokens)
        {
            llmAgent.numPredict = maxPredictTokens;
        }

        organisms.StartTracking(gameObject);
        sceneSnapshot.ResetEnvironment();
        narrationLoop = StartCoroutine(NarrationLoop());
    }

    private void OnApplicationQuit()
    {
        StopNarration();
    }

    private void OnDisable()
    {
        StopNarration();
    }

    private void StopNarration()
    {
        if (narrationLoop == null)
        {
            return;
        }

        narrationVersion++; // Invalidate pending results，防止停用前的请求覆盖新旁白。
        StopCoroutine(narrationLoop);
        narrationLoop = null;
        organisms.StopTracking();

        if (llmAgent != null && pendingNarration != null && !pendingNarration.IsCompleted)
        {
            try
            {
                llmAgent.CancelRequests();
            }
            catch (Exception)
            {
                // Ignore teardown races while exiting Play Mode.
            }
        }
    }

    private IEnumerator NarrationLoop()
    {
        var interval = new WaitForSeconds(Mathf.Max(0.5f, narrationIntervalSeconds));
        while (true)
        {
            yield return interval;
            if (llmAgent == null || narrationText == null)
            {
                yield break;
            }
            if (llmAgent.llmAgent == null || (pendingNarration != null && !pendingNarration.IsCompleted))
            {
                continue;
            }

            pendingNarration = NarrateAsync(narrationVersion);
            while (!pendingNarration.IsCompleted)
            {
                yield return null;
            }
        }
    }

    private async Task NarrateAsync(int version)
    {
        string previousText = narrationText.text;
        try
        {
            var round = sceneSnapshot.Build(organisms, EnvironmentPreferenceUtility.GetCurrentEnvironment());
            if (round.Prompt == null)
            {
                narrationText.text = "The terrarium is quiet.";
                return;
            }

            // Final response only；流式片段可能含未清理的字数附注。
            string result = await llmAgent.Chat(round.Prompt, addToHistory: false);

            if (CanDisplay(version))
            {
                string text = S_LLM_TextFilter.Clean(result, maxNarrationChars);
                if (round.PlantSpecies != null && !S_LLM_TextFilter.MentionsPlant(text, round.PlantSpecies))
                    text = S_LLM_TextFilter.LimitLength(round.PlantFallback, maxNarrationChars);

                narrationText.text = text.Length > 0 ? text : previousText;
                if (text.Length > 0)
                    sceneSnapshot.RecordDisplayed(round, organisms);
            }
        }
        catch (Exception ex)
        {
            if (CanDisplay(version))
            {
                narrationText.text = previousText;
                Debug.LogWarning($"{nameof(S_LLMAgentExpression)} narration failed: {ex.Message}", this);
            }
        }
    }

    private bool CanDisplay(int version)
    {
        return this != null && isActiveAndEnabled && version == narrationVersion && narrationText != null;
    }
}
