using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    /// <summary>Quiet sage scenery leaves the original robot and mechanic palette in the foreground.</summary>
    public static class RoomColorFocus
    {
        public static Color Background(Color source)
        {
            float gray = source.r * .2126f + source.g * .7152f + source.b * .0722f;
            Color soft = Color.Lerp(new Color(gray, gray, gray, source.a), source, .72f);
            return new Color(soft.r * .76f * .95f, soft.g * .76f * .985f, soft.b * .76f, source.a);
        }
    }
}
