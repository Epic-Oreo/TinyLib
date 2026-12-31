using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace TinyLib
{
  /// <summary>
  /// Helpers for editing a custom machine's own menu (CustomMachineDefinition.EditPrefab / OnSpawn /
  /// OnRecipeSelected). The menu is the copied building's world-space uGUI canvas, so the game still
  /// opens, places and scales it. Work with GameObjects and the machine class's field names
  /// ("outputSlot", "recipeSelectUI"...), so content mods don't need the uGUI/TextMeshPro references.
  ///
  /// Rules: hide things with SetActive(false), never delete or rename them (the game's code points
  /// at them directly); add new elements with <see cref="Clone"/>, so they keep the game's font and style.
  /// UserData/TinyLib/Machines/&lt;machine id&gt;.txt lists every element (<see cref="Describe"/>).
  /// </summary>
  public static class MachineUi
  {
    /// <summary>
    /// The element a machine field points at, e.g. Element(prefab, "outputSlot") on a cooking-pot copy.
    /// <paramref name="machine"/> is the prefab (in EditPrefab) or a placed machine (in OnSpawn). Null if missing.
    /// </summary>
    public static GameObject Element(GameObject machine, string fieldName)
    {
      Component behaviour = MachineComponent(machine);
      FieldInfo field = behaviour?.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
      object value = field?.GetValue(behaviour);
      GameObject found = value as GameObject ?? (value as Component)?.gameObject;
      if (found == null)
        Internal.Diag.Warning($"MachineUi.Element: '{machine?.name}' has no element '{fieldName}' (see UserData/TinyLib/Machines/).");
      return found;
    }

    /// <summary>A child by path of names from <paramref name="root"/>, e.g. "Canvas/RecipeSelect/Output". Inactive ones too. Null if missing.</summary>
    public static GameObject Find(GameObject root, string path)
    {
      if (root == null || string.IsNullOrEmpty(path)) return null;
      Transform at = root.transform;
      foreach (string name in path.Split('/'))
      {
        at = at.Cast<Transform>().FirstOrDefault(c => c.name == name);
        if (at == null)
        {
          Internal.Diag.Warning($"MachineUi.Find: no '{path}' under '{root.name}' (stopped at '{name}').");
          return null;
        }
      }
      return at.gameObject;
    }

    /// <summary>
    /// A copy of <paramref name="template"/> (and its children) named <paramref name="name"/>, under
    /// <paramref name="parent"/> (default: next to the template), active. Buttons lose their click
    /// actions (they'd do the original's); add your own in OnSpawn.
    /// </summary>
    public static GameObject Clone(GameObject template, string name, Transform parent = null)
    {
      if (template == null) throw new ArgumentNullException(nameof(template));
      GameObject copy = Object.Instantiate(template, parent != null ? parent : template.transform.parent, false);
      copy.name = name;
      copy.SetActive(true);
      foreach (Button b in copy.GetComponentsInChildren<Button>(true))
        b.onClick = new Button.ButtonClickedEvent();
      return copy;
    }

    /// <summary>Sets the text of the first TextMeshPro text on or under <paramref name="element"/>.</summary>
    public static void SetText(GameObject element, string text)
    {
      TMP_Text t = element != null ? element.GetComponentInChildren<TMP_Text>(true) : null;
      if (t != null) t.SetText(text);
      else Internal.Diag.Warning($"MachineUi.SetText: '{element?.name}' has no text.");
    }

    /// <summary>Tints the image or text on <paramref name="element"/> (the game tints one white sprite for most panels).</summary>
    public static void SetColor(GameObject element, Color color)
    {
      Graphic g = element != null ? element.GetComponent<Graphic>() : null;
      if (g != null) g.color = color;
      else Internal.Diag.Warning($"MachineUi.SetColor: '{element?.name}' has no image or text.");
    }

    /// <summary>Sets the sprite of the Image on <paramref name="element"/>.</summary>
    public static void SetSprite(GameObject element, Sprite sprite)
    {
      Image i = element != null ? element.GetComponent<Image>() : null;
      if (i != null) i.sprite = sprite;
      else Internal.Diag.Warning($"MachineUi.SetSprite: '{element?.name}' has no image.");
    }

    /// <summary>
    /// Places a UI element relative to its parent: <paramref name="anchor"/> is the point on the parent
    /// (0,0 = bottom left, 1,1 = top right) and on the element, <paramref name="offset"/> moves it from there.
    /// </summary>
    public static void Place(GameObject element, Vector2 anchor, Vector2 offset)
    {
      if (!(element?.transform is RectTransform rt)) return;
      rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
      rt.anchoredPosition = offset;
    }

    /// <summary>
    /// Puts <paramref name="element"/> next to <paramref name="target"/> as its sibling, upright (keeping
    /// its own scale: the game's texts are big fonts scaled to 0.3), whatever the target's own rotation
    /// or flip (the recipe arrow is rotated):
    /// <paramref name="elementPoint"/> of the element (0,0 = bottom left, 1,1 = top right) goes on
    /// <paramref name="targetPoint"/> of the target as it appears, moved by <paramref name="offset"/>.
    /// It's left out of the parent's automatic layout, so the row doesn't shift.
    /// E.g. under a slot: PlaceBy(label, slot, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Vector2.zero).
    /// </summary>
    public static void PlaceBy(GameObject element, GameObject target, Vector2 targetPoint, Vector2 elementPoint, Vector2 offset)
    {
      if (!(element?.transform is RectTransform rt) || !(target?.transform is RectTransform tt)) return;
      Transform parent = tt.parent;
      rt.SetParent(parent, false);
      rt.localRotation = Quaternion.identity;
      rt.localScale = new Vector3(Mathf.Abs(rt.localScale.x), Mathf.Abs(rt.localScale.y), 1f);
      var layout = element.GetComponent<LayoutElement>() ?? element.AddComponent<LayoutElement>();
      layout.ignoreLayout = true;

      // The target's box as it appears, in the parent's space (handles its rotation and flips).
      var corners = new Vector3[4];
      tt.GetWorldCorners(corners);
      Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
      foreach (Vector3 c in corners)
      {
        Vector2 p = parent != null ? (Vector2)parent.InverseTransformPoint(c) : (Vector2)c;
        min = Vector2.Min(min, p);
        max = Vector2.Max(max, p);
      }
      rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
      rt.pivot = elementPoint;
      Vector2 at = min + Vector2.Scale(max - min, targetPoint) + offset;
      // anchoredPosition is from the parent's centre with centred anchors.
      Vector2 parentCentre = parent is RectTransform pr ? pr.rect.center : Vector2.zero;
      rt.anchoredPosition = at - parentCentre;
    }

    /// <summary>Text look: font size (0 = keep), and one line (no wrapping) unless <paramref name="wrap"/>.</summary>
    public static void SetTextStyle(GameObject element, float fontSize, bool wrap = false)
    {
      TMP_Text t = element != null ? element.GetComponentInChildren<TMP_Text>(true) : null;
      if (t == null)
      {
        Internal.Diag.Warning($"MachineUi.SetTextStyle: '{element?.name}' has no text.");
        return;
      }
      if (fontSize > 0f)
      {
        t.enableAutoSizing = false;
        t.fontSize = fontSize;
      }
      t.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
    }

    /// <summary>The font size of the first text on or under <paramref name="element"/>, or 0.</summary>
    public static float FontSize(GameObject element)
    {
      TMP_Text t = element != null ? element.GetComponentInChildren<TMP_Text>(true) : null;
      return t != null ? t.fontSize : 0f;
    }

    /// <summary>
    /// The element tree of a machine (prefab or placed): path, active or not, components, the text
    /// shown, and which machine fields point at it. Written to UserData/TinyLib/Machines/ when the
    /// machine is built, before EditPrefab runs.
    /// </summary>
    public static string Describe(GameObject machine)
    {
      if (machine == null) return "(none)";
      Component behaviour = MachineComponent(machine);
      var fieldsByObject = new Dictionary<GameObject, List<string>>();
      if (behaviour != null)
      {
        foreach (FieldInfo f in behaviour.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
          object v = f.GetValue(behaviour);
          GameObject go = v as GameObject ?? (v as Component)?.gameObject;
          if (go == null) continue;
          if (!fieldsByObject.TryGetValue(go, out var names)) fieldsByObject[go] = names = new List<string>();
          names.Add(f.Name);
        }
      }

      var sb = new StringBuilder();
      sb.AppendLine($"{machine.name} ({behaviour?.GetType().Name ?? "no machine class"})");
      sb.AppendLine("path [inactive] : components | size, position, rotation, scale | \"text\" font size | <- machine fields");
      void Walk(Transform t, string path)
      {
        GameObject go = t.gameObject;
        var parts = new List<string>
        {
          path + (go.activeSelf ? "" : " [inactive]") + " : " +
          string.Join(", ", go.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name))
        };
        if (t is RectTransform r)
        {
          string box = $"size {r.rect.width:0.#}x{r.rect.height:0.#} at {r.anchoredPosition.x:0.#},{r.anchoredPosition.y:0.#}";
          float z = r.localEulerAngles.z;
          if (Mathf.Abs(z) > 0.01f) box += $", rotated {z:0.#}";
          if (r.localScale != Vector3.one) box += $", scale {r.localScale.x:0.##},{r.localScale.y:0.##}";
          parts.Add(box);
        }
        TMP_Text text = go.GetComponent<TMP_Text>();
        if (text != null) parts.Add($"\"{(text.text ?? "").Replace("\n", " ")}\" size {text.fontSize:0.#}");
        if (fieldsByObject.TryGetValue(go, out var names)) parts.Add("<- " + string.Join(", ", names));
        sb.AppendLine(string.Join(" | ", parts));
        foreach (Transform child in t) Walk(child, path + "/" + child.name);
      }
      Walk(machine.transform, machine.name);
      return sb.ToString();
    }

    /// <summary>The crafting class (CookingPot, Oven...) on a machine object.</summary>
    internal static Component MachineComponent(GameObject machine)
    {
      if (machine == null) return null;
      return (Component)machine.GetComponent<CookingPot>() ?? (Component)machine.GetComponent<Oven>()
             ?? (Component)machine.GetComponent<JuiceBarrel>() ?? (Component)machine.GetComponent<Windmill>()
             ?? machine.GetComponent<FermentationRock>();
    }
  }
}
