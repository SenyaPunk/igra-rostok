using Rostok.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>
    /// Корень 2D-слоя сцены: тема, колбы каналов (они же площадки эмулятора), подсказки, затемнения под текст.
    /// Сам 2D-слой минимален — основное происходит в 3D-сцене.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class UiRoot : MonoBehaviour
    {
        static PanelSettings _panel;
        static Texture2D _scrimLeft, _scrimTop, _scrimBottom;
        public enum ScrimSide { Left, Top, Bottom }

        public VisualElement Root { get; private set; }
        public VisualElement Content { get; private set; }
        public ChannelGaugesView Gauges { get; private set; }
        public bool TouchInput { get; private set; }

        Label _toast;
        float _toastUntil;

        public static PanelSettings SharedPanel
        {
            get
            {
                if (_panel != null) return _panel;
                _panel = ScriptableObject.CreateInstance<PanelSettings>();
                _panel.name = "RostokPanel";
                _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/RostokTheme");
                _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                _panel.referenceResolution = new Vector2Int(1920, 1080);
                _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                _panel.match = 0.5f;
                _panel.sortingOrder = 10;
                return _panel;
            }
        }

        void Awake()
        {
            var doc = GetComponent<UIDocument>();
            if (doc.panelSettings == null) doc.panelSettings = SharedPanel;
            Root = doc.rootVisualElement;
            Root.Clear();
            var sheet = Resources.Load<StyleSheet>("UI/Theme");
            if (sheet != null && !Root.styleSheets.Contains(sheet)) Root.styleSheets.Add(sheet);
            Root.pickingMode = PickingMode.Ignore;

            Content = new VisualElement { name = "content", pickingMode = PickingMode.Ignore };
            Content.AddToClassList("screen");
            Root.Add(Content);

            Gauges = new ChannelGaugesView();
            Root.Add(Gauges);

            // Нижнее затемнение под легенду и подсказки: на светлой оранжерее светлый текст иначе теряется.
            Root.Insert(0, Scrim(ScrimSide.Bottom));
            _toast = new Label { name = "toast", pickingMode = PickingMode.Ignore };
            _toast.AddToClassList("toast");
            Root.Add(_toast);

            ApplySettings();
            RostokApp.Instance.SettingsChanged += ApplySettings;
        }

        void OnDestroy()
        {
            if (RostokApp.Instance != null) RostokApp.Instance.SettingsChanged -= ApplySettings;
        }

        public void ApplySettings()
        {
            var s = RostokApp.Instance.Settings;
            TouchInput = Application.isMobilePlatform || Touchscreen.current != null;
            Gauges.SetTouch(TouchInput);
            Root.EnableInClassList("has-pads", TouchInput);
            Root.EnableInClassList("large-text", s.Accessibility.LargeText);
            Root.EnableInClassList("high-contrast", s.Accessibility.HighContrast);
            Root.EnableInClassList("reduce-motion", s.Accessibility.ReduceMotion);
        }

        /// <summary>Мягкое затемнение под текстом: слева (меню, блокнот), сверху (подпись урока) или снизу (легенда, подсказки).</summary>
        public VisualElement Scrim(bool top) => Scrim(top ? ScrimSide.Top : ScrimSide.Left);

        public VisualElement Scrim(ScrimSide side)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            switch (side)
            {
                case ScrimSide.Top:
                    e.AddToClassList("scrim--top");
                    e.style.backgroundImage = new StyleBackground(_scrimTop ??= Gradient(1, 0.8f));
                    break;
                case ScrimSide.Bottom:
                    e.AddToClassList("scrim--bottom");
                    e.style.backgroundImage = new StyleBackground(_scrimBottom ??= Gradient(2, 0.6f));
                    break;
                default:
                    e.AddToClassList("scrim");
                    e.style.backgroundImage = new StyleBackground(_scrimLeft ??= Gradient(0, 0.82f));
                    break;
            }
            return e;
        }

        /// <summary>dir: 0 — слева направо, 1 — сверху вниз, 2 — снизу вверх.</summary>
        static Texture2D Gradient(int dir, float maxAlpha)
        {
            const int n = 256;
            bool horizontal = dir == 0;
            var t = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var c = new Color(0.055f, 0.15f, 0.12f);
            for (int i = 0; i < n; i++)
            {
                float k = i / (n - 1f);                        // 0 у края экрана, 1 вглубь сцены
                float a = maxAlpha * Mathf.Pow(1f - k, 1.35f); // плавный спад без видимой границы
                var col = new Color(c.r, c.g, c.b, a);
                if (dir == 0) t.SetPixel(i, 0, col);
                else if (dir == 1) t.SetPixel(0, n - 1 - i, col); // строка n-1 текстуры — верх элемента
                else t.SetPixel(0, i, col);
            }
            t.Apply();
            return t;
        }

        public void Toast(string text, bool coActivation = false, float seconds = 2.4f)
        {
            _toast.text = text;
            _toast.EnableInClassList("toast--lilac", coActivation);
            _toast.AddToClassList("toast--visible");
            _toastUntil = Time.unscaledTime + seconds;
        }

        void Update()
        {
            Gauges.Refresh(RostokApp.Instance.Signals.Current, RostokApp.Instance.Settings.Channels);
            if (_toastUntil > 0 && Time.unscaledTime > _toastUntil)
            {
                _toast.RemoveFromClassList("toast--visible");
                _toastUntil = 0;
            }
        }
    }
}
