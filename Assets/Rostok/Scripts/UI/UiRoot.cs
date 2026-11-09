using Rostok.Core;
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
        static Texture2D _scrimLeft, _scrimRight, _scrimTop, _scrimBottom;
        public enum ScrimSide { Left, Right, Top, Bottom, Full }

        public VisualElement Root { get; private set; }
        /// <summary>Область без вырезов экрана (чёлка, «островок», скругления, жестовая полоса iOS/Android).</summary>
        public VisualElement Safe { get; private set; }
        public VisualElement Content { get; private set; }
        public ChannelGaugesView Gauges { get; private set; }
        public bool TouchInput { get; private set; }
        public static bool BackPressedThisFrame => BackInput.PressedThisFrame;

        // Opt-in capture overrides, set before the first scene loads. Normal devices use Screen.safeArea.
        public static bool ForceTouch { get; set; }
        public static Vector4? SafeInsetsOverride { get; set; } // left, top, right, bottom, in physical pixels
        public static Rect EffectiveSafeArea
        {
            get
            {
                if (!SafeInsetsOverride.HasValue) return Screen.safeArea;
                var i = SafeInsetsOverride.Value;
                return Rect.MinMaxRect(i.x, i.w, Screen.width - i.z, Screen.height - i.y);
            }
        }

        Label _connectionText;
        VisualElement _connectionOverlay;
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

            // Нижнее затемнение под легенду и подсказки: на светлой оранжерее светлый текст иначе теряется.
            Root.Add(Scrim(ScrimSide.Bottom));
            Root.Add(Scrim(ScrimSide.Right));

            // Всё интерактивное и текстовое — внутри безопасной области экрана (Screen.safeArea).
            Safe = new VisualElement { name = "safe", pickingMode = PickingMode.Ignore };
            Safe.style.position = Position.Absolute;
            Root.Add(Safe);

            Content = new VisualElement { name = "content", pickingMode = PickingMode.Ignore };
            Content.AddToClassList("screen");
            Safe.Add(Content);

            Gauges = new ChannelGaugesView();
            Safe.Add(Gauges);

            _toast = new Label { name = "toast", pickingMode = PickingMode.Ignore };
            _toast.AddToClassList("toast");
            Safe.Add(_toast);
            _connectionOverlay = new VisualElement { name = "signal-pause" };
            _connectionOverlay.AddToClassList("signal-pause");
            _connectionOverlay.style.display = DisplayStyle.None;
            _connectionText = new Label(); _connectionText.AddToClassList("signal-pause__text");
            var exit = new Button(() => {
                var app = RostokApp.Instance;
                if (app.Host.ReturnToHost()) return;
                app.Settings.Source = app.Settings.IsPattern ? SignalSourceKind.PatternStreamEmulator : SignalSourceKind.ChannelEmulator;
                app.SaveSettings();
                UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
            }) { text = "Назад в меню" };
            exit.AddToClassList("signal-pause__exit"); exit.style.position = Position.Relative; exit.style.top = 0; exit.style.right = 0;
            _connectionOverlay.Add(_connectionText); _connectionOverlay.Add(exit); Root.Add(_connectionOverlay);
            Root.RegisterCallback<GeometryChangedEvent>(_ => ApplySafeArea());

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
            TouchInput = ForceTouch || Application.isMobilePlatform || Touchscreen.current != null;
            Gauges.SetTouch(TouchInput);
            Root.EnableInClassList("left-hand", s.HealthyHand == HealthyHand.Left);
            Root.EnableInClassList("right-hand", s.HealthyHand == HealthyHand.Right);
            Root.EnableInClassList("has-pads", TouchInput);
            Root.EnableInClassList("large-text", s.Accessibility.LargeText);
            Root.EnableInClassList("high-contrast", s.Accessibility.HighContrast);
            Root.EnableInClassList("reduce-motion", s.Accessibility.ReduceMotion);
        }

        /// <summary>Мягкое затемнение под текстом: слева (меню, блокнот), сверху (подпись урока) или снизу (легенда, подсказки).</summary>
        public VisualElement Scrim(bool top) => Scrim(top ? ScrimSide.Top : ScrimSide.Left);

        /// <summary>Backdrops cover the display; only text and controls belong to Safe.</summary>
        public VisualElement AddScrim(bool top) => AddScrim(top ? ScrimSide.Top : ScrimSide.Left);

        public VisualElement AddScrim(ScrimSide side)
        {
            var e = Scrim(side);
            Root.Insert(Root.IndexOf(Safe), e);
            return e;
        }

        public VisualElement Scrim(ScrimSide side)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            switch (side)
            {
                case ScrimSide.Full:
                    e.AddToClassList("scrim--full");
                    break;
                case ScrimSide.Right:
                    e.AddToClassList("scrim--right");
                    e.style.backgroundImage = new StyleBackground(_scrimRight ??= Gradient(3, 0.88f));
                    break;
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

        /// <summary>dir: 0 — слева направо, 1 — сверху вниз, 2 — снизу вверх, 3 — справа налево.</summary>
        static Texture2D Gradient(int dir, float maxAlpha)
        {
            const int n = 256;
            bool horizontal = dir == 0 || dir == 3;
            var t = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var c = new Color(0.055f, 0.15f, 0.12f);
            for (int i = 0; i < n; i++)
            {
                float k = i / (n - 1f);                        // 0 у края экрана, 1 вглубь сцены
                float a = maxAlpha * Mathf.Pow(1f - k, 1.35f); // плавный спад без видимой границы
                var col = new Color(c.r, c.g, c.b, a);
                if (dir == 0) t.SetPixel(i, 0, col);
                else if (dir == 3) t.SetPixel(n - 1 - i, 0, col);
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

        Rect _lastSafe;
        Vector2Int _lastScreen;

        /// <summary>Отступы от выреза/скруглений экрана в координатах панели (1920×1080 с масштабом).</summary>
        void ApplySafeArea()
        {
            var safe = EffectiveSafeArea;
            _lastSafe = safe; _lastScreen = new Vector2Int(Screen.width, Screen.height);
            float w = Root.resolvedStyle.width, h = Root.resolvedStyle.height;
            if (float.IsNaN(w) || w <= 0f || Screen.width <= 0) return;
            float kx = w / Screen.width, ky = h / Screen.height;
            Safe.style.left = safe.xMin * kx;
            Safe.style.right = (Screen.width - safe.xMax) * kx;
            Safe.style.top = (Screen.height - safe.yMax) * ky;   // safeArea считается от нижнего края
            Safe.style.bottom = safe.yMin * ky;
        }

        void Update()
        {
            if (EffectiveSafeArea != _lastSafe || Screen.width != _lastScreen.x || Screen.height != _lastScreen.y) ApplySafeArea();
            Gauges.Refresh(RostokApp.Instance.Signals.Current, RostokApp.Instance.Settings.Channels);
            var connection = RostokApp.Instance.Signals.Connection;
            _connectionOverlay.style.display = connection.Paused ? DisplayStyle.Flex : DisplayStyle.None;
            if (connection.Paused)
            {
                _connectionOverlay.BringToFront();
                _connectionOverlay.Q<Button>().text = RostokApp.Instance.Host.Active ? "Вернуться в приложение" : "Продолжить с эмулятором";
                _connectionText.text = connection.Holding ? "Нет сигнала от датчиков. Проверь браслет, игра продолжится сама."
                    : $"Сигнал вернулся. Продолжим через {Mathf.CeilToInt(connection.ResumeRemaining)} с.";
            }
            if (_toastUntil > 0 && Time.unscaledTime > _toastUntil)
            {
                _toast.RemoveFromClassList("toast--visible");
                _toastUntil = 0;
            }
        }
    }
}
