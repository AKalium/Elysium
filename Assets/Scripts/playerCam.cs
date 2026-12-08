using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Camera))]
public class playerCam : MonoBehaviour
{
    [SerializeField, Min(0f)] private float moveSpeed = 10f;
    [SerializeField, Min(0f)] private float zoomSpeed = 20f;
    [SerializeField, Min(0.1f)] private float minZoom = 3f;
    [SerializeField, Min(0.1f)] private float maxZoom = 20f;

    private InputAction moveAction;
    private Camera controlledCamera;
    private GridPlacementSystem grid;
    private bool dragging;
    private Vector2 previousPointer;

    private void LateUpdate()
    {
        if (grid == null) grid = FindAnyObjectByType<GridPlacementSystem>();

        UpdateDrag();
        if (grid == null) return;

        Rect bounds = grid.WorldBounds;
        bounds.width = bounds.width - 2;
        float aspect = controlledCamera.aspect;
        float maxMapZoom = Mathf.Min(bounds.height * 0.5f, bounds.width * 0.5f / aspect);
        float zoomLimit = Mathf.Min(maxZoom, maxMapZoom);
        float zoom = controlledCamera.orthographicSize;
        var mouse = Mouse.current;

        // Read UI hover after the EventSystem has processed this frame's pointer input.
        if (!DisasterSystem.IsCutsceneOpen && !CityPauseMenu.BlocksGameplayInput && mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            Vector2 pointer = mouse.position.ReadValue();
            if (scroll != 0f && controlledCamera.pixelRect.Contains(pointer) && !grid.IsPointerOverUI(pointer))
                zoom = Mathf.Clamp(zoom - scroll * zoomSpeed * 0.01f,
                    Mathf.Min(minZoom, zoomLimit), zoomLimit);
        }

        controlledCamera.orthographicSize = Mathf.Min(zoom, zoomLimit);
        ClampCameraPosition(bounds);
    }

    private void UpdateDrag()
    {
        var mouse = Mouse.current;
        if (DisasterSystem.IsCutsceneOpen || CityPauseMenu.BlocksGameplayInput ||
            grid == null || mouse == null || grid.HasBuildingSelection || grid.IsReclaiming ||
            !grid.HasMapHover || !mouse.leftButton.isPressed)
        {
            dragging = false;
            return;
        }
        Vector2 pointer = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame)
        {
            dragging = true;
            previousPointer = pointer;
        }
        if (!dragging) return;
        Vector3 previousWorld = controlledCamera.ScreenToWorldPoint(previousPointer);
        Vector3 currentWorld = controlledCamera.ScreenToWorldPoint(pointer);
        transform.position += previousWorld - currentWorld;
        previousPointer = pointer;
    }

    private void Awake()
    {
        controlledCamera = GetComponent<Camera>();
        controlledCamera.orthographic = true;
        grid = GetComponent<GridPlacementSystem>();

        moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/rightArrow");
    }

    private void OnEnable()
    {
        moveAction?.Enable();
    }

    private void OnDisable()
    {
        moveAction?.Disable();
    }

    private void Update()
    {
        if (DisasterSystem.IsCutsceneOpen || CityPauseMenu.BlocksGameplayInput) return;
        Vector2 input = moveAction.ReadValue<Vector2>();
        if (input.sqrMagnitude > 1f)
        {
            input.Normalize();
        }

        Vector3 movement = transform.right * input.x + transform.up * input.y;
        transform.position += movement * moveSpeed * Time.unscaledDeltaTime;
    }

    private void ClampCameraPosition(Rect bounds)
    {
        float halfHeight = controlledCamera.orthographicSize;
        float halfWidth = halfHeight * controlledCamera.aspect;

        Vector2 travel = Vector2.Max(Vector2.zero, bounds.size * 0.5f - new Vector2(halfWidth, halfHeight));
        Vector2 center = bounds.center;

        Vector3 position = transform.position;
        position.x = Mathf.Clamp(position.x, center.x - travel.x, center.x + travel.x);
        position.y = Mathf.Clamp(position.y, center.y - travel.y, center.y + travel.y);
        transform.position = position;
    }
}
