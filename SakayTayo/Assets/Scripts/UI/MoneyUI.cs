using TMPro;
using UnityEngine;
using SakayTayo.Save;

/// <summary>Shows the wallet balance in a TMP label. Put one on every money label, in any scene.</summary>
public class MoneyUI : MonoBehaviour
{
    [SerializeField] TMP_Text label;
    [SerializeField] string format = "{0:N0}";
    [Tooltip("Optional. Leave empty to find the wallet in this scene automatically.")]
    [SerializeField] PlayerWallet wallet;

    PlayerWallet bound;

    void OnEnable() => Bind();

    void Start()
    {
        Bind();      // in case the wallet was not ready in OnEnable
        Refresh();   // covers a save that loaded before this label subscribed
    }

    void OnDisable()
    {
        if (bound != null) bound.BalanceChanged -= OnChanged;
        bound = null;
    }

    void Bind()
    {
        if (bound != null) return;
        var w = wallet != null ? wallet : FindFirstObjectByType<PlayerWallet>();
        if (w == null) return;
        bound = w;
        bound.BalanceChanged += OnChanged;
        Refresh();
    }

    void OnChanged(int value) => label.text = string.Format(format, value);

    void Refresh()
    {
        if (bound != null) OnChanged(bound.Balance);
    }
}