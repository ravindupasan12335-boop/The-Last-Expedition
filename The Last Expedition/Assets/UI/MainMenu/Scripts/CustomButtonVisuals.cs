using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class CustomButtonVisuals : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private Image buttonImage;
    [SerializeField] private TMP_Text buttonText;
    [SerializeField] private Color normalTextColor = Color.white;
    [SerializeField] private Color pressedTextColor = Color.black;

    private bool isHovered = false;

    private void Awake()
    {
        if (buttonImage == null) buttonImage = GetComponent<Image>();
        if (buttonText == null) buttonText = GetComponentInChildren<TMP_Text>();

        SetNormalState();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
        buttonImage.enabled = true;
        buttonText.color = normalTextColor;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        SetNormalState();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        buttonImage.enabled = true;
        buttonText.color = pressedTextColor;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        buttonText.color = normalTextColor;
        buttonImage.enabled = isHovered;
    }

    private void SetNormalState()
    {
        buttonImage.enabled = false;
        buttonText.color = normalTextColor;
    }
}