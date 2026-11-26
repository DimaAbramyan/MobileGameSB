using UnityEngine;

// Constrain only this panel to the intersection of ScreenRoot, Safe Area and the existing bars.
[RequireComponent(typeof(RectTransform))]
public sealed class InfinitePreparationBounds : MonoBehaviour
{
    [SerializeField] private RectTransform resourceBar, bottomNavigation, content;
    private readonly Vector3[] corners = new Vector3[4];
    private RectTransform target;
    private Rect lastSafe, lastParent;
    private int width, height;
    private bool refresh = true;
    private void OnEnable() { target = (RectTransform)transform; refresh = true; }
    private void OnRectTransformDimensionsChange() => refresh = true;
    private void LateUpdate()
    {
        if (target == null || target.parent is not RectTransform parent) return;
        if (refresh || width != Screen.width || height != Screen.height || lastSafe != Screen.safeArea || lastParent != parent.rect) Apply();
    }
    private Rect ScreenRect(RectTransform rect, Camera camera)
    {
        rect.GetWorldCorners(corners);
        var min = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        var max = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
    }
    public static Rect Available(Rect central, Rect safe, Rect top, Rect bottom)
    {
        float x0 = Mathf.Max(central.xMin,safe.xMin), x1 = Mathf.Min(central.xMax,safe.xMax);
        float y0 = Mathf.Max(central.yMin,safe.yMin,bottom.yMax), y1 = Mathf.Min(central.yMax,safe.yMax,top.yMin);
        return Rect.MinMaxRect(x0,y0,Mathf.Max(x0,x1),Mathf.Max(y0,y1));
    }
    public static Rect ValidSafeArea(int width, int height, Rect reported)
    {
        // Device Simulator can report the previous viewport for one resize frame.
        return reported.width > 0 && reported.height > 0 && reported.xMin >= 0 && reported.yMin >= 0
            && reported.xMax <= width && reported.yMax <= height ? reported : new Rect(0,0,width,height);
    }
    public void Apply()
    {
        target ??= (RectTransform)transform;
        if (target.parent is not RectTransform parent || resourceBar == null || bottomNavigation == null) return;
        var canvas = GetComponentInParent<Canvas>(); var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Rect top = ScreenRect(resourceBar,camera), bottom = ScreenRect(bottomNavigation,camera);
        Rect background = Available(ScreenRect(parent,camera),new Rect(0,0,Screen.width,Screen.height),top,bottom);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,background.min,camera,out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,background.max,camera,out Vector2 max);
        target.anchorMin = Vector2.zero; target.anchorMax = Vector2.one;
        target.offsetMin = min - parent.rect.min; target.offsetMax = max - parent.rect.max;
        if (content != null)
        {
            Rect safe = Available(background,ValidSafeArea(Screen.width,Screen.height,Screen.safeArea),top,bottom);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(target,safe.min,camera,out min);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(target,safe.max,camera,out max);
            content.anchorMin = Vector2.zero; content.anchorMax = Vector2.one;
            content.offsetMin = min-target.rect.min; content.offsetMax = max-target.rect.max;
        }
        width = Screen.width; height = Screen.height; lastSafe = Screen.safeArea; lastParent = parent.rect; refresh = false;
    }
}
