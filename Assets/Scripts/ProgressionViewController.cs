using System.Collections;
using UnityEngine;

/// <summary>Transitions the player camera between the upgrade and skill tree world panels.</summary>
public sealed class ProgressionViewController : MonoBehaviour
{
    [SerializeField] private Transform cameraRig;
    [SerializeField] private Transform upgradeTreeFocus;
    [SerializeField] private Transform skillTreeFocus;
    [SerializeField] private float focusTransitionDuration = 0.75f;

    public static ProgressionViewController Instance { get; private set; }
    private Coroutine focusTransition;

    private void Awake()
    {
        Instance = this;
    }

    /// <summary>Smoothly focuses the upgrade tree panel.</summary>
    public void FocusUpgradeTree() => Focus(upgradeTreeFocus);

    /// <summary>Smoothly focuses the skill tree panel.</summary>
    public void FocusSkillTree() => Focus(skillTreeFocus);

    private void Focus(Transform target)
    {
        if (focusTransition != null) StopCoroutine(focusTransition);
        focusTransition = StartCoroutine(TransitionTo(target.position, target.rotation));
    }

    private IEnumerator TransitionTo(Vector3 targetPosition, Quaternion targetRotation)
    {
        var startPosition = cameraRig.position;
        var startRotation = cameraRig.rotation;
        var elapsed = 0f;
        while (elapsed < focusTransitionDuration)
        {
            elapsed += Time.deltaTime;
            var progress = Mathf.SmoothStep(0f, 1f, elapsed / focusTransitionDuration);
            PlayerPerspectiveController.Instance.SetCameraPose(Vector3.Lerp(startPosition, targetPosition, progress), Quaternion.Slerp(startRotation, targetRotation, progress));
            yield return null;
        }
        PlayerPerspectiveController.Instance.SetCameraPose(targetPosition, targetRotation);
        focusTransition = null;
    }
}
