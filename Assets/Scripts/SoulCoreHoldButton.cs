using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Binds a Soul Core action to its button click event.</summary>
public class SoulCoreHoldButton : MonoBehaviour
{
    private Button button;

    void Awake()
    {
        button = GetComponent<Button>();
    }

    /// <summary>Connects the action invoked by the button click and shared hold-repeat behavior.</summary>
    public void Initialize(Action buttonAction)
    {
        button.onClick.AddListener(buttonAction.Invoke);
    }
}
