namespace Rostok.Core.Meta
{
    /// <summary>
    /// Общий контракт событий игры для мета-систем (очки, миссии, достижения, утомление, история).
    /// Уровни (ветка feat/levels) только ИЗЛУЧАЮТ события, мета (ветка feat/meta) только ПОТРЕБЛЯЕТ.
    /// Файл одинаковый в обеих ветках: путь Assets/Rostok/Scripts/Core/Meta/GameEvents.cs. Менять только через Claude.
    /// </summary>
    public enum GameEventType
    {
        SessionStarted,
        LevelStarted,          // LevelId, Difficulty
        LevelCompleted,        // LevelId, Difficulty, Stars (0..3), Value = очки уровня
        LevelFailed,           // LevelId, Difficulty
        SeedCollected,         // Value = номер семени
        WallBump,
        CoActivationAccidental,// совместное сокращение вне крюка/вне ожидаемого момента, Value = длительность, с
        AnchorGrab,            // намеренное совместное сокращение у крюка, Value = время от появления крюка в досягаемости до захвата, с
        AnchorRelease,         // Value = сколько висел, с
        AnchorSlip,            // крюк был нужен (порыв/течение), а захвата не было
        ModeSwitched,          // смена режима полёт ↔ полив (уровень 3), Value = 0 полёт / 1 полив
        BandHoldCompleted,     // удержание силы в полосе, Value = длительность, с
        RestHoldCompleted,     // удержание покоя, Value = длительность, с
        Reaction,              // Value = секунды от появления задания до первого правильного движения
        GateOpened,            // шлюз открыт (уровень 2)
        FlowerWatered,         // цветок полит вовремя и нужной силой (уровень 3), Value = точность 0..1
        FlowerMissed,
        PauseOpened,
        FatigueWarning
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
