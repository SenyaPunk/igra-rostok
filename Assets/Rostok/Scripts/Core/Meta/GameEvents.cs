namespace Rostok.Core.Meta
{
    /// <summary>
    /// Общий контракт событий игры для мета-систем (очки, миссии, достижения, утомление, история).
    /// Симуляция уровней отправляет события, MetaService обрабатывает их и обновляет прогресс.
    /// </summary>
    public enum GameEventType
    {
        SessionStarted,
        LevelStarted,          // LevelId, Difficulty
        LevelCompleted,        // LevelId, Difficulty, Stars (0..3), Value = очки уровня
        LevelFailed,           // LevelId, Difficulty
        SeedCollected,         // Value = номер семени
        WallBump,
        CoActivationAccidental,// неожиданное совместное сокращение, Value = длительность, с
        AnchorGrab,            // legacy saved event id
        AnchorRelease,         // legacy saved event id
        AnchorSlip,            // legacy saved event id
        ModeSwitched,          // Value = 0 полёт / 1 полив / 2 хват / 3 шлюз (совместимо с историей полива)
        BandHoldCompleted,     // удержание силы в полосе, Value = длительность, с
        RestHoldCompleted,     // удержание покоя, Value = длительность, с
        Reaction,              // Value = секунды от появления задания до первого правильного движения
        GateOpened,            // шлюз открыт (уровень 2)
        FlowerWatered,         // цветок полит вовремя и нужной силой (уровень 3), Value = точность 0..1
        FlowerMissed,
        PauseOpened,
        FatigueWarning,
        SeedLost,              // legacy saved event id
        SeedGripped,           // Value = индекс капсулы, количество учитывает SeedCollected
        CapsuleCracked,        // Value = индекс капсулы; только счётчик, без штрафа
        CapsuleRegrown,        // Value = индекс капсулы
        CapsuleMissed,         // Value = индекс пропущенной капсулы; без штрафа
        FinaleStageCompleted // Value = completed stage, 1..3
    }

    public struct GameEvent
    {
        public GameEventType Type;
        /// <summary>Секунды с начала сессии.</summary>
        public float Time;
        public float Value;
        public string LevelId;
        public int Stars;
        public DifficultyLevel Difficulty;

        public static GameEvent Of(GameEventType type, float time, float value = 0f, string levelId = null, int stars = 0, DifficultyLevel difficulty = DifficultyLevel.Normal)
            => new GameEvent { Type = type, Time = time, Value = value, LevelId = levelId, Stars = stars, Difficulty = difficulty };
    }

    /// <summary>Получатель событий. Реализуется мета-системами; уровни получают его через RostokApp (или null-объект).</summary>
    public interface IGameEventSink
    {
        void Emit(GameEvent e);
    }

    public sealed class NullGameEventSink : IGameEventSink
    {
        public static readonly NullGameEventSink Instance = new NullGameEventSink();
        public void Emit(GameEvent e) { }
    }
}
