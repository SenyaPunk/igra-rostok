using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Rostok.Core
{
    /// <summary>Жесты словаря СПППР (ТЗ, Поток 2).</summary>
    public enum Gesture { Neutral, Flexion, Extension, Pronation, Supination, Adduction, Abduction }

    /// <summary>
    /// Пакет СПППР по жёсткому контракту ТЗ:
    /// {"timestamp_ms": 1720000000123, "dist": {"neutral":0.05,"flexion":0.65,"extension":0.15,"pronation":0.05,"supination":0.05,"adduction":0.03,"abduction":0.02}}
    /// timestamp_ms — внутренний таймер микроконтроллера, не синхронизирован с часами телефона.
    /// </summary>
    public struct GesturePacket
    {
        public long TimestampMs;
        public float Neutral, Flexion, Extension, Pronation, Supination, Adduction, Abduction;

        public static readonly string[] Keys = { "neutral", "flexion", "extension", "pronation", "supination", "adduction", "abduction" };

        public float this[Gesture g]
        {
            get
            {
                switch (g)
                {
                    case Gesture.Flexion: return Flexion;
                    case Gesture.Extension: return Extension;
                    case Gesture.Pronation: return Pronation;
                    case Gesture.Supination: return Supination;
                    case Gesture.Adduction: return Adduction;
                    case Gesture.Abduction: return Abduction;
                    default: return Neutral;
                }
            }
            set
            {
                switch (g)
                {
                    case Gesture.Flexion: Flexion = value; break;
                    case Gesture.Extension: Extension = value; break;
                    case Gesture.Pronation: Pronation = value; break;
                    case Gesture.Supination: Supination = value; break;
                    case Gesture.Adduction: Adduction = value; break;
                    case Gesture.Abduction: Abduction = value; break;
                    default: Neutral = value; break;
                }
            }
        }

        public string ToJson()
        {
            var sb = new StringBuilder(160);
            sb.Append("{\"timestamp_ms\":").Append(TimestampMs.ToString(CultureInfo.InvariantCulture)).Append(",\"dist\":{");
            for (int i = 0; i < Keys.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('"').Append(Keys[i]).Append("\":").Append(this[(Gesture)i].ToString("0.####", CultureInfo.InvariantCulture));
            }
            sb.Append("}}");
            return sb.ToString();
        }

        /// <summary>
        /// Разбор пакета. Терпим к пробелам, порядку ключей и лишним полям; отсутствующие вероятности = 0.
        /// Возвращает false для битых пакетов (их нужно просто пропустить, а не падать).
        /// </summary>
        public static bool TryParse(string json, out GesturePacket packet)
        {
            packet = default;
            if (string.IsNullOrEmpty(json)) return false;
            if (!TryNumberAfter(json, "\"timestamp_ms\"", 0, out double ts, out _)) return false;
            int distAt = json.IndexOf("\"dist\"", StringComparison.Ordinal);
            if (distAt < 0) return false;
            packet.TimestampMs = (long)ts;
            bool any = false;
            for (int i = 0; i < Keys.Length; i++)
            {
                if (TryNumberAfter(json, "\"" + Keys[i] + "\"", distAt, out double v, out _))
                {
                    if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
                    packet[(Gesture)i] = (float)Math.Max(0, Math.Min(1, v));
                    any = true;
                }
            }
            return any;
        }

        static bool TryNumberAfter(string s, string key, int from, out double value, out int end)
        {
            value = 0; end = -1;
            int k = s.IndexOf(key, from, StringComparison.Ordinal);
            if (k < 0) return false;
            int i = s.IndexOf(':', k + key.Length);
            if (i < 0) return false;
            i++;
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            int start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++;
            end = i;
            return i > start && double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
    }

    /// <summary>Транспорт потока СПППР: эмулятор, BLE-драйвер, сокет. Возвращает очередной пакет как строку JSON.</summary>
    public interface IPatternTransport
    {
        /// <summary>Забрать следующий полученный пакет, если он есть. Вызывается в цикле до false.</summary>
        bool TryDequeue(out string json);
        void Reset();
    }

    /// <summary>
    /// Превращает поток вероятностей СПППР в два управляющих канала игры.
    /// Разгибание (extension) — канал 1 (вверх), сгибание (flexion) — канал 2 (вниз): вектор = flexion − extension (ТЗ).
    /// - Delta time — только по разнице timestamp_ms между пакетами (часы МК не синхронизированы с телефоном).
    /// - Jitter 10–100+ мс — значения интерполируются к цели, без рывков.
    /// - Потеря пакетов > 200 мс — плавное гашение к покою (инерция), без зависания.
    /// - Единичные ошибки классификации прощаются: медиана трёх последних пакетов + сглаживание.
    /// </summary>
    public sealed class PatternStreamDecoder
    {
        public const float StaleSeconds = 0.2f;
        public bool HoldLastWhenStale;
        public bool AllowAction3 = true;
        public float FollowSeconds = 0.06f;   // постоянная интерполяции к цели
        public float DecaySeconds = 0.25f;    // гашение при потере связи

        readonly Queue<(float extension, float flexion, float turn)> _window = new Queue<(float, float, float)>(3);
        long _lastDeviceTs = long.MinValue;
        float _sinceLastPacket = 999f;
        float _targetUp, _targetDown;
        float _axis, _turn;
        public float Up { get; private set; }
        public float Down { get; private set; }
        public int PacketsAccepted { get; private set; }
        public int PacketsRejected { get; private set; }
        public float LastDeviceDeltaMs { get; private set; }
        public bool Stale => _sinceLastPacket > StaleSeconds;

        public void Reset()
        {
            _window.Clear(); _lastDeviceTs = long.MinValue; _sinceLastPacket = 999f;
            _targetUp = _targetDown = _axis = _turn = Up = Down = 0f; LastDeviceDeltaMs = 0f;
        }

        /// <summary>Принять пакет. Пакеты со старым или повторным временем МК отбрасываются.</summary>
        public bool Accept(in GesturePacket p)
        {
            if (_lastDeviceTs != long.MinValue && p.TimestampMs <= _lastDeviceTs) { PacketsRejected++; return false; }
            LastDeviceDeltaMs = _lastDeviceTs == long.MinValue ? 0f : p.TimestampMs - _lastDeviceTs;
            _lastDeviceTs = p.TimestampMs;
            _sinceLastPacket = 0f;

            float sum = p.Neutral + p.Flexion + p.Extension + p.Pronation + p.Supination + p.Adduction + p.Abduction;
            if (sum <= 1e-4f) { PacketsRejected++; return false; }
            if (_window.Count == 3) _window.Dequeue();
            _window.Enqueue((p.Extension / sum, p.Flexion / sum, AllowAction3 ? Math.Max(p.Pronation, p.Supination) / sum : 0f));
            // Wait for three samples after reset; a classifier error in the first
            // or second packet must not become an immediate turn command either.
            if (_window.Count < 3)
            {
                _targetUp = _targetDown = 0f;
                PacketsAccepted++;
                return true;
            }
            // Median in class-confidence space: one turn error cannot create Both even
            // when its neighbours are different (extension followed by flexion).
            float ext = Median(0), flex = Median(1), turn = Median(2);
            float axis = flex - ext;
            float strength = Math.Max(ext, flex);
            _targetUp = axis < 0 ? Remap(strength, -axis) : 0f;
            _targetDown = axis > 0 ? Remap(strength, axis) : 0f;
            // Действие 3 — пронация или супинация, а не смесь противоположных классов.
            if (turn >= 0.45f && turn > ext && turn > flex)
                _targetUp = _targetDown = Remap(turn, turn);

            PacketsAccepted++;
            return true;
        }

        static float Remap(float confidence, float margin)
        {
            // Уверенность ниже 0.35 — шум; от 0.35 до 1 — линейно в 0..1, с учётом отрыва от противоположного класса.
            float c = (confidence - 0.35f) / 0.65f;
            c = c < 0 ? 0 : c > 1 ? 1 : c;
            float m = margin < 0 ? 0 : margin > 1 ? 1 : margin;
            return c * (0.4f + 0.6f * m);
        }

        float Median(int which)
        {
            var arr = new float[_window.Count];
            int i = 0;
            foreach (var w in _window) arr[i++] = which == 0 ? w.extension : which == 1 ? w.flexion : w.turn;
            Array.Sort(arr);
            return arr[arr.Length / 2];
        }

        /// <summary>Шаг по времени телефона: интерполяция к цели или гашение при потере пакетов.</summary>
        public SignalFrame Update(float dt)
        {
            if (!(dt > 0f)) return new SignalFrame(Up, Down);
            _sinceLastPacket += dt;
            if (HoldLastWhenStale && _sinceLastPacket > SignalConnection.HoldAfter) return new SignalFrame(Up, Down);
            bool decay = Stale && !HoldLastWhenStale;
            float k = MathUtil.ExpAlpha(dt, decay ? DecaySeconds : FollowSeconds);
            float targetAxis = decay ? 0f : _targetUp - _targetDown;
            float targetTurn = decay ? 0f : Math.Min(_targetUp, _targetDown);
            // A signed axis passes through zero on a change of direction. Smoothing
            // two exclusive channels independently would invent a third gesture.
            _axis += (targetAxis - _axis) * k;
            _turn += (targetTurn - _turn) * k;
            if (decay)
            {
                if (Math.Abs(_axis) < 0.002f) _axis = 0f;
                if (_turn < 0.002f) _turn = 0f;
            }
            Up = _turn + Math.Max(0f, _axis);
            Down = _turn + Math.Max(0f, -_axis);
            return new SignalFrame(Up, Down);
        }
    }

    /// <summary>
    /// Эмулятор СПППР: из «намерения» (сила каналов от клавиатуры/площадок) генерирует JSON-пакеты по контракту
    /// с реалистичными дефектами: интервал 10–110 мс, редкие паузы 250–400 мс, потери, ошибки классификатора,
    /// собственные часы МК с произвольным стартом.
    /// </summary>
    public sealed class PatternStreamEmulator : IPatternTransport
    {
        public float MinIntervalMs = 10f, MaxIntervalMs = 110f;
        public float LossProbability = 0.04f;
        public float BurstProbability = 0.01f;      // вероятность длинной паузы (обрыв связи)
        public float MisclassProbability = 0.04f;   // единичный пакет с неверным классом
        public float Noise = 0.04f;

        readonly Random _rng;
        readonly Queue<string> _queue = new Queue<string>();
        double _deviceClockMs;
        double _untilNextMs;
        float _intentUp, _intentDown;

        public PatternStreamEmulator(int seed = 12345)
        {
            _rng = new Random(seed);
            _deviceClockMs = 1_720_000_000_000d + _rng.Next(0, 10_000_000);
        }

        /// <summary>Задать намерение пользователя (0..1 для каждого канала).</summary>
        public void SetIntent(float up, float down) { _intentUp = MathUtil.Clean(up); _intentDown = MathUtil.Clean(down); }

        public void Tick(float dt)
        {
            _deviceClockMs += dt * 1000.0;
            _untilNextMs -= dt * 1000.0;
            while (_untilNextMs <= 0)
            {
                double interval = MinIntervalMs + _rng.NextDouble() * (MaxIntervalMs - MinIntervalMs);
                if (_rng.NextDouble() < BurstProbability) interval += 250 + _rng.NextDouble() * 150;
                _untilNextMs += interval;
                if (_rng.NextDouble() < LossProbability) continue;
                _queue.Enqueue(MakePacket((long)(_deviceClockMs + _untilNextMs - interval)).ToJson());
            }
        }

        GesturePacket MakePacket(long ts)
        {
            var p = new GesturePacket { TimestampMs = ts };
            float ext = 0.02f + 0.9f * _intentUp, flex = 0.02f + 0.9f * _intentDown;
            float rest = Math.Max(0.05f, 1f - Math.Max(ext, flex));
            p.Neutral = rest; p.Extension = ext; p.Flexion = flex;
            p.Pronation = 0.03f; p.Supination = 0.03f; p.Adduction = 0.02f; p.Abduction = 0.02f;
            // W+S или касание обеих колб выражает один распознаваемый жест — супинацию.
            if (_intentUp > 0f && _intentDown > 0f)
            {
                float turn = 0.02f + 0.9f * Math.Min(_intentUp, _intentDown);
                p.Extension = p.Flexion = 0.02f;
                p.Supination = turn;
                p.Neutral = Math.Max(0.05f, 1f - turn);
            }
            if (_rng.NextDouble() < MisclassProbability)
            {
                var wrong = (Gesture)_rng.Next(0, 7);
                p[wrong] = p[wrong] + 0.7f;
            }
            float sum = 0f;
            for (int i = 0; i < 7; i++)
            {
                float v = Math.Max(0.001f, p[(Gesture)i] + (float)((_rng.NextDouble() * 2 - 1) * Noise));
                p[(Gesture)i] = v; sum += v;
            }
            for (int i = 0; i < 7; i++) p[(Gesture)i] = p[(Gesture)i] / sum;
            return p;
        }

        public bool TryDequeue(out string json)
        {
            if (_queue.Count > 0) { json = _queue.Dequeue(); return true; }
            json = null; return false;
        }

        public void Reset() { _queue.Clear(); _untilNextMs = 0; _intentUp = _intentDown = 0f; }
    }
}
