using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    // Tutorial delivery can relocate the receiver. Its stand must still reach the floor.
    public sealed class ReceiverPedestalSupport : MonoBehaviour
    {
        public Transform ReceiverModel, Pedestal;
        public float FloorY;
        void LateUpdate() => Refresh();
        public void Refresh()
        {
            if (!ReceiverModel || !Pedestal) return;
            var body = ArtFixtureGeometry.Named(ReceiverModel, "_Static_Body");
            if (!body) return;
            var bowl = body.bounds; var stand = ArtFixtureGeometry.Bounds(Pedestal);
            float height = Mathf.Max(.1f, bowl.min.y-FloorY);
            var scale = Pedestal.localScale; scale.y *= height/Mathf.Max(.001f,stand.size.y); Pedestal.localScale=scale;
            stand = ArtFixtureGeometry.Bounds(Pedestal);
            Pedestal.position += new Vector3(bowl.center.x-stand.center.x,FloorY-stand.min.y,bowl.center.z-stand.center.z);
        }
    }
}
