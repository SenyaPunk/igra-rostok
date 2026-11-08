namespace Rostok.Core.Levels
{
    public sealed class LevelResult
    {
        public float Time;
        public int SeedsCollected, SeedsTotal, WallBumps, WetHits, GatesFirstTry, GatesOpened;
        public int FlowersWatered, FlowersTotal, FlowersMissed;
        public int IntentionalCoActivations, AccidentalCoActivations, AnchorSlips, CommandsCompleted;
        public float WateringAccuracy;
        public int Stars;

        /// <summary>Временная оценка чистоты. После слияния её заменит ScoreCalculator ветки мета.</summary>
        public void CalculateStars()
        {
            int opportunities = SeedsTotal + FlowersTotal;
            float completion = opportunities == 0 ? 1f : (float)(SeedsCollected + FlowersWatered) / opportunities;
            int faults = WallBumps + WetHits + AccidentalCoActivations + AnchorSlips;
            Stars = 1;
            if (completion >= 0.65f && faults <= 8) Stars = 2;
            if (completion >= 0.90f && faults <= 2 && (FlowersWatered == 0 || WateringAccuracy >= 0.8f)) Stars = 3;
        }
    }
}
