using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>Connects the decompression control and displays compression details while hovered.</summary>
public class PrestigeControls : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [FormerlySerializedAs("resetCubeButton"), SerializeField] private Button decompressCubeButton;
    [SerializeField] private TMP_Text compressionInfoText;
    [SerializeField] private GameObject compressionInfoBackground;
    private CanvasGroup decompressCubeCanvasGroup;
    private bool isButtonHovered;

    public static PrestigeControls Instance { get; private set; }

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        decompressCubeButton.onClick.AddListener(GameController.instance.DecompressCube);
        decompressCubeCanvasGroup = decompressCubeButton.GetComponent<CanvasGroup>();
        compressionInfoText.gameObject.SetActive(true);
        compressionInfoBackground.SetActive(false);
        Refresh();
    }

    /// <summary>Refreshes button availability and compression multiplier details.</summary>
    public void Refresh()
    {
        var controller = GameController.instance;
        var canDecompress = controller.CompressionLevel > 0;
        decompressCubeCanvasGroup.alpha = canDecompress ? 1f : 0f;
        decompressCubeCanvasGroup.interactable = canDecompress && !TerrainChunkManager.instance.IsDecompressing;
        decompressCubeCanvasGroup.blocksRaycasts = canDecompress;
        decompressCubeButton.interactable = canDecompress && !TerrainChunkManager.instance.IsDecompressing;
        compressionInfoText.text = $"COMPRESSION LEVEL {controller.CompressionLevel}\nRESOURCE VALUE MULTIPLIER  x{LargeNumberFormatter.Format(controller.resourceValue)}\nDENSITY MULTIPLIER  x{LargeNumberFormatter.Format(controller.CubeHardnessMultiplier)}";
        compressionInfoText.gameObject.SetActive(true);
        compressionInfoBackground.SetActive(isButtonHovered && canDecompress);
    }

    /// <summary>Shows the compression readout while the button is hovered.</summary>
    public void OnPointerEnter(PointerEventData eventData)
    {
        isButtonHovered = true;
        Refresh();
    }

    /// <summary>Hides the compression readout after the pointer leaves the button.</summary>
    public void OnPointerExit(PointerEventData eventData)
    {
        isButtonHovered = false;
        compressionInfoBackground.SetActive(false);
    }
}
