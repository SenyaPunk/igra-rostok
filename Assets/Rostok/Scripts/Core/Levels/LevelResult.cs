namespace Rostok.Core.Levels
{
    public sealed class LevelResult
    {
        public float Time, FirstStationSeconds;
        public float Channel1Seconds, Channel2Seconds, BothSeconds, RestSeconds;
        public int Score, AnchorsGrabbed, CleanHolds, AssistedStations, BonusScore;
        public float Channel1Fraction => Channel1Seconds + Channel2Seconds > 0f ? Channel1Seconds / (Channel1Seconds + Channel2Seconds) : 0.5f;
        public int SeedsLost;
        public int SeedsGripped, CapsuleCracks, CapsulesMissed;
        public int SeedsCollected, SeedsTotal, WallBumps, WetHits, GatesFirstTry, GatesOpened;
        public int FlowersWatered, FlowersTotal, FlowersMissed;
        public int IntentionalCoActivations, AccidentalCoActivations, AnchorSlips, CommandsCompleted;
        public float WateringAccuracy;
        public int Stars;

        /// <summary>Локальная оценка для автономной симуляции; UI получает итог ScoreCalculator из MetaService.</summary>
        public void CalculateStars()
        {
            int opportunities = SeedsTotal + FlowersTotal;
            float completion = opportunities == 0 ? 1f : (float)(SeedsCollected + FlowersWatered) / opportunities;
            int faults = WallBumps + WetHits + AccidentalCoActivations + AnchorSlips;
            Stars = 1;
            if (completion >= 0.65f && faults <= 8) Stars = 2;
            if (completion >= 0.90f && faults <= 2 && (FlowersWatered == 0 || WateringAccuracy >= 0.8f)) Stars = 3;
            if (AssistedStations > 0) Stars = 1;
        }
    }
}
