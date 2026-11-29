using UnityEngine;

public class MinimapFollow : MonoBehaviour
{
    [SerializeField] private Transform tricycle;
    [SerializeField] private RectTransform playerArrow;

    private void LateUpdate()
    {
        if (tricycle == null) return;

        // Follow the tricycle's X/Y while keeping North locked up
        transform.position = new Vector3(tricycle.position.x, tricycle.position.y, -10f);

        // Rotate the centered yellow arrow to match the tricycle's heading
        if (playerArrow != null)
        {
            playerArrow.localEulerAngles = new Vector3(0f, 0f, tricycle.eulerAngles.z);
        }
    }
}