using UnityEngine;
using UnityEngine.UI;
using SakayTayo.Vehicle;

public class UpgradeCardUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private UpgradeShop shop;
    [SerializeField] private VehicleUpgrade upgrade;
    [SerializeField] private Button purchaseButton;

    private void Awake()
    {
        if (shop == null)
            shop = FindFirstObjectByType<UpgradeShop>();

        if (purchaseButton == null)
            purchaseButton = GetComponentInChildren<Button>();
    }

    private void OnEnable()
    {
        if (purchaseButton != null)
            purchaseButton.onClick.AddListener(OnPurchaseClicked);

        if (shop != null)
        {
            shop.PurchaseAttempted += OnShopStateChanged;
            shop.UpgradeAcquired += OnUpgradeAcquired;
        }

        RefreshButtonState();
    }

    private void OnDisable()
    {
        if (purchaseButton != null)
            purchaseButton.onClick.RemoveListener(OnPurchaseClicked);

        if (shop != null)
        {
            shop.PurchaseAttempted -= OnShopStateChanged;
            shop.UpgradeAcquired -= OnUpgradeAcquired;
        }
    }

    private void Update()
    {
        // Keeps button interactability synced after save data loads or balance changes
        RefreshButtonState();
    }

    private void OnPurchaseClicked()
    {
        if (shop == null || upgrade == null) return;

        PurchaseResult result = shop.TryPurchase(upgrade);
        Debug.Log($"[UpgradeCardUI] {upgrade.id} purchase result: {result}");
        RefreshButtonState();
    }

    private void OnShopStateChanged(VehicleUpgrade item, PurchaseResult result) => RefreshButtonState();
    private void OnUpgradeAcquired(VehicleUpgrade item) => RefreshButtonState();

    private void RefreshButtonState()
    {
        if (purchaseButton == null || shop == null || upgrade == null) return;
        purchaseButton.interactable = (shop.CanPurchase(upgrade) == PurchaseResult.Success);
    }
}