using Leviathan.Contracts;
using UnityEngine;
using UnityEngine.UIElements;

namespace Leviathan.Electronics
{
    /// <summary>The sonar picture in the HUD: the very same picture as on the boat, or nothing when there is no sonar. Its size and place come from whoever adds it.</summary>
    public sealed class SonarPanel : VisualElement
    {
        RenderTexture shown; SonarView view = SonarView.Chirp2D;
        public SonarView View { get => view; set { view = value; shown = null; } }

        public SonarPanel() { pickingMode = PickingMode.Ignore; style.display = DisplayStyle.None; }

        /// <summary>Once a frame.</summary>
        public void Tick(SonarModule sonar)
        {
            var p = sonar?.Picture(view); style.display = p != null ? DisplayStyle.Flex : DisplayStyle.None; if (p == null) { shown = null; return; }
            if (p != shown) { shown = p; style.backgroundImage = new StyleBackground(Background.FromRenderTexture(p)); } MarkDirtyRepaint();
        }
    }
}
