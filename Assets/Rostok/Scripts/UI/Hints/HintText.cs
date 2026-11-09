using Rostok.Core;

namespace Rostok.UI.Hints
{
    public static class HintText
    {
        public static string Resolve(string text, string sceneId = null)
        {
            var terms = ControlTerms.Current;
            if(sceneId=="lesson_both")return terms.PauseHint;
            // The same switch enters grip or watering. Its command depends on the
            // control mode, while the illustration's source text names only EMG.
            if (sceneId == "intro_seed_hall" || sceneId == "intro_seed_hall_hover" || sceneId == "intro_heart")
            {
                if (text == "{BothVerb} — режим хвата" || text == "Зависни — режим хвата" || text == "{BothVerb} — режим полива")
                    return terms.ModeEntryCaption;
            }
            return (text ?? "").Replace("Мягко сожми второй мышцей", terms.GripForceCaption)
                .Replace("Держи силу в полосе", terms.ForceBandCaption)
                .Replace("{BothVerb}", terms.BothVerb).Replace("{UpVerb}", terms.UpVerb)
                .Replace("{DownVerb}", terms.DownVerb).Replace("{RestVerb}", terms.RestVerb);
        }
    }
}
