using System.Collections.Generic;
using Rostok.Core;
using Rostok.Core.Levels;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        // All placement is expressed in room length, structural bays and LevelSpec landmarks.
        // Imported model bounds are aligned after scaling: native pivots differ between the kit pieces.
        void MakeRoomLayout(LevelSpec spec, DifficultyProfile profile)
        {
            bool water = spec.Id == "water-channels", heart = spec.Id == "greenhouse-heart";
            float length = spec.Route.Length;
            const float margin = 24f, bayWidth = 8f;
            float fullSpan = Mathf.Ceil((length + margin * 2f) / bayWidth) * bayWidth;
            float layoutCenter = -margin + fullSpan * .5f;
            MakeSceneArt(water, heart);
            var floor = Box("Каменный пол: опора комнаты", new Vector3(layoutCenter, -.16f, 1.7f),
                new Vector3(fullSpan, .32f, 11f), _cream, _scenery);
            RegisterArtSupportRoot(floor.transform);
            // This rail is also the real attachment point used by the mechanic suspension rigs.
            var ceiling = Box("Несущая потолочная балка", new Vector3(layoutCenter, 8.5f, 4f),
                new Vector3(fullSpan, .22f, .34f), _sage, _scenery);
            RegisterArtSupportRoot(ceiling.transform);
            var edge = Box("Латунный шов передней дорожки", new Vector3(layoutCenter, .015f, -2.35f),
                new Vector3(fullSpan, .025f, .07f), _brass, _scenery);
            RegisterArtSupport(edge.transform);
            // Large, quiet slabs retain the reference's limestone floor without a noisy checkerboard.
            for (float x = -margin; x <= -margin + fullSpan; x += 2f)
            {
                var seam = Box("Шов каменной плиты", new Vector3(x, .008f, 1.5f), new Vector3(.018f, .012f, 9.5f), _modelPalette[6], _scenery);
                RegisterArtSupport(seam.transform);
            }
            int bays = Mathf.CeilToInt((length + margin * 2f) / bayWidth);
            for (int i = 0; i < bays; i++)
            {
                float x = -margin + i * bayWidth + bayWidth * .5f;
                var bay = new GameObject("Пролёт оранжереи " + i).transform; bay.SetParent(_scenery, false);
                RoomArchitecture(bay, x, bayWidth, i, heart);
                bool quiet = NearRoomMechanic(spec, x, 3.4f);
                if (water) RoomWaterBay(bay, x, i, quiet);
                else if (heart) RoomHeartBay(bay, x, i, quiet);
                else RoomSeedBay(bay, x, i, quiet);
                if (!quiet) RoomHangingLamp(x - 2.8f, 4.6f, heart ? 1.15f : .95f);
                if (heart || i % 2 == 0) RoomHangingPlant(x + 2.6f, heart ? "20-hanging-pot-flowers" : "19-hanging-pot-ivy", heart ? 2f : 1.6f);
                // Front plan stays below the route and is sparse enough to preserve the robot silhouette.
                if (i % 2 == 0 && !NearRoomMechanic(spec, x - 1.3f, 3.5f))
                {
                    var front = new GameObject("Передний план: низкий сад").transform; front.SetParent(_scenery, false);
                    RoomPlanter(front, x - 1.3f, -2f, heart ? "11-shrub-flowering" : water ? "13-hosta-rosette" : "12-fern-rosette", heart ? 1.15f : .8f, .42f);
                }
            }
            // Landmarks follow the mechanic coordinates even when N1 shortens a room.
            foreach (var gate in spec.Sluices)
            {
                var surround = new GameObject("Сад по сторонам шлюза").transform; surround.SetParent(_scenery, false);
                RoomPlanter(surround, gate.X - 2.8f, 3.9f, water ? "12-fern-rosette" : "24-lavender-cluster", 1.1f, .55f);
                RoomPlanter(surround, gate.X + 2.8f, 3.9f, heart ? "11-shrub-flowering" : "03-daisy-white", 1.35f, .55f);
            }
            // The finish has a real base and a framed back wall; no receiver floats at flight height.
            var finish = new GameObject("Финальный сад и каменный пьедестал").transform; finish.SetParent(_scenery, false);
            float deckX = heart ? spec.Flowers[spec.FinalFlowerIndex].X + .15f : spec.FinishX + .8f;
            float deckTop = heart ? .96f : Mathf.Max(.6f, spec.FinishY - 1f);
            if (!heart)
            {
                var receiverAssembly=new GameObject("Приёмник на наборном пьедестале").transform;receiverAssembly.SetParent(_mechanics,false);
                float baseY=0f;
                if(water)
                {
                    var dock=RoomModel("04-platform-long",false,receiverAssembly,new Vector3(deckX,0,.6f),.38f,2.6f,4.1f);
                    if(dock)baseY=ArtFixtureGeometry.Bounds(dock.transform).max.y-transform.position.y;
                }
                var plinth=Model("11-column-short",false,receiverAssembly,new Vector3(deckX,baseY,.1f),1f);
                if(plinth)
                {
                    ArtFitModel(plinth,deckTop-baseY,1.3f);
                    var bounds=ArtFixtureGeometry.Bounds(plinth.transform);var scale=plinth.transform.localScale;
                    scale.z*=1.3f/Mathf.Max(.001f,bounds.size.z);plinth.transform.localScale=scale;
                    RegisterArtSupport(plinth.transform);
                }
                var receiver = RoomModel("23-seed-receiver", false, receiverAssembly, new Vector3(deckX, deckTop, .1f), .65f);
                if (receiver && plinth) ArtFixtureGeometry.SeatReceiver(receiver.transform, plinth.transform);
            }
            RoomModel("19-stone-portal", false, finish, new Vector3(spec.FinishX + 2.2f, 0f, 5.3f), 6.9f, 6.7f);
            RoomPlanter(finish, spec.FinishX - 1.5f, 3.7f, heart ? "11-shrub-flowering" : "05-lily-cream", heart ? 2.25f : 1.5f, .68f);
            RoomPlanter(finish, spec.FinishX + 4.3f, 3.8f, heart ? "24-lavender-cluster" : "12-fern-rosette", heart ? 1.8f : 1.2f, .7f);
        }

        void RoomArchitecture(Transform root, float x, float width, int bay, bool heart)
        {
            for (int panel = 0; panel < 4; panel++)
            {
                float px = x - width * .5f + 1f + panel * 2f;
                RoomModel("16-wall-base", false, root, new Vector3(px, 0, 5.8f), 1.1f, 2.03f);
                RoomModel("15-window-wall", false, root, new Vector3(px, 1.09f, 5.9f), 5.8f, 2.03f);
            }
            // Arches and columns are separate authored kit models, both grounded on the same slab.
            RoomModel("14-greenhouse-arch", false, root, new Vector3(x, 0, 5.3f), 7.8f, width - .15f);
            var column = RoomModel("12-column-tall", false, root, new Vector3(x - width * .5f, 0, 4f), 8.5f, .52f, .52f);
            if (column) column.transform.Rotate(0,180,0); // Plain shaft face receives the lamp; ornamental insets face the wall.
            var lintel = RoomModel("13-beam-horizontal", false, root, new Vector3(x, 6.85f, 5.65f), .25f, width + .1f, .36f);
            // Column lanterns carry their wall bracket, and the bracket touches the column.
            var lantern = RoomModel("30-lamp-wall", false, root, new Vector3(x - width * .5f, 4.25f, 3.7f), 1.35f, 0f, 0f, false);
            if (lantern && column)
            {
                var chainSource=Model("29-lamp-hanging",false,null,Vector3.zero,1f);
                ArtFixtureGeometry.AddLampLink(lantern.transform,chainSource);Destroy(chainSource);
                var saddle=ArtFixtureGeometry.MountLamp(lantern.transform, column.transform, Vector3.back);
                _ownedMeshes.Add(saddle.GetComponent<MeshFilter>().sharedMesh);
                RegisterArtWallMount(saddle,column.transform);
                RegisterArtWallMount(lantern.transform, saddle);
            }
            if (heart)
            {
                var fixture = new GameObject("Гирлянда на подвесах к перемычке").transform; fixture.SetParent(root, false);
                var garland = RoomModel("42-vine-garland", false, fixture, new Vector3(x, 5.35f, 5.05f), 1.3f, width - .6f, 0f, false);
                if (garland) RoomGarlandHangers(garland.transform, fixture, 6.92f);
                RegisterArtSupport(fixture, true, "Гирлянда с двумя видимыми подвесами");
            }
        }

        void RoomSeedBay(Transform root, float x, int index, bool quiet)
        {
            float direction = index % 2 == 0 ? 1f : -1f;
            if (!quiet)
            {
                float shelfHeight = index % 3 == 1 ? 2.7f : 3.3f;
                RoomSeedFurniture("32-seed-shelf", root, new Vector3(x - direction * 1.7f, 0, 3.55f), shelfHeight, shelfHeight < 3f ? 2.15f : 2.65f);
                if (index % 3 != 2)
                    RoomSeedFurniture("20-seed-bank-niche", root, new Vector3(x + direction * 1.9f, 0, 4.8f), 4.15f, 2.6f);
                else RoomPlanter(root, x + direction * 2.3f, 4.3f, "11-shrub-flowering", 2.1f, .56f);
            }
            else RoomSeedFurniture("32-seed-shelf", root, new Vector3(x + 2.5f, 0, 4.2f), 2.7f, 2.15f);
            float benchX = x + direction * .55f;
            var bench = RoomModel("31-planting-bench", false, root, new Vector3(benchX, 0, 3.05f), 1.25f, 2.7f);
            float top = bench ? RoomBounds(bench.transform).max.y - transform.position.y : 1.25f;
            RoomModel("28-seed-jar", false, root, new Vector3(benchX - .8f, top, 2.95f), .52f);
            RoomModel("27-seed-pod", false, root, new Vector3(benchX + .15f, top, 3f), .57f);
            RoomModel("22-planter-round", true, root, new Vector3(benchX + .75f, top, 3.05f), .34f);
            RoomModel(index % 2 == 0 ? "01-seedling-two" : "02-seedling-four", true, root, new Vector3(benchX + .75f, top + .27f, 3.05f), .4f);
            RoomModel("33-seed-crate", false, root, new Vector3(x - 3f, 0, 3.2f), .95f);
            if (index % 2 == 0) RoomModel("33-seed-crate", false, root, new Vector3(x - 2.55f, .93f, 3.45f), .66f);
        }

        void RoomSeedFurniture(string id, Transform parent, Vector3 at, float height, float width)
        {
            var furniture = new GameObject(id + ": банки на полках").transform;
            furniture.SetParent(parent, false);
            var frame = RoomModel(id, false, furniture, at, height, width, 0f, false);
            if (frame)
            {
                // SOCKET_Jar transforms are authored contact points on the actual shelf boards.
                // Keep frame + jars as one grounded furniture assembly; an AABB for all boards
                // cannot describe the contact surface of a middle shelf separately.
                foreach (var socket in frame.GetComponentsInChildren<Transform>(true))
                {
                    if (!socket.name.StartsWith("SOCKET_Jar", System.StringComparison.Ordinal)) continue;
                    Vector3 basePoint = transform.InverseTransformPoint(socket.position);
                    basePoint.z -= .06f;
                    RoomModel("28-seed-jar", false, furniture, basePoint, id == "32-seed-shelf" ? height * .2f : height * .17f, 0f, 0f, false);
                }
            }
            RegisterArtSupport(furniture, false, "Стеллаж с банками семян на полках");
        }

        void RoomWaterBay(Transform root, float x, int index, bool quiet)
        {
            if (index % 3 != 2)
                RoomModel("35-water-tank", false, root, new Vector3(x + (quiet || index % 3 == 1 ? 2.55f : -1.8f), 0, 4.2f), quiet || index % 3 == 1 ? 2.45f : 3.7f);
            else RoomPlanter(root, x - 2.15f, 4.3f, "12-fern-rosette", 1.3f, .6f);
            // The plumbing sits on brackets fixed to the window mullions, with a continuous inlet/outlet.
            float pipeY = index % 2 == 0 ? 2.8f : 4.3f;
            for (int segment = 0; segment < 4; segment++)
            {
                float px = x - 3f + segment * 1.55f;
                var plumbing = new GameObject("Стеклянная труба на опоре").transform; plumbing.SetParent(root, false);
                RoomModel("36-pipe-straight", false, plumbing, new Vector3(px, pipeY, 4.6f), .52f, 1.6f, 0f, false);
                Box("Хомут стеклянной трубы на стене", new Vector3(px, pipeY + .28f, 5.2f), new Vector3(.13f, .8f, 1.05f), _brass, plumbing);
                Box("Кронштейн трубы на цоколе", new Vector3(px, (pipeY + .3f) * .5f, 5.58f), new Vector3(.1f, pipeY + .3f, .12f), _sage, plumbing);
                RegisterArtSupport(plumbing, false, "Стеклянная труба и её опорный кронштейн");
            }
            var elbow = RoomModel("37-pipe-elbow", false, root, new Vector3(x + 3f, pipeY, 4.6f), .9f, 0f, 0f, false);
            if (elbow) RoomPipeFittingSupport(elbow.transform, root, x+3f, pipeY);
            var tee = RoomModel("38-pipe-tee", false, root, new Vector3(x - .8f, pipeY, 4.6f), .9f, 0f, 0f, false);
            if (tee) RoomPipeFittingSupport(tee.transform, root, x-.8f, pipeY);
            if (index % 2 == 0)
            {
                var bridge = RoomModel("08-bridge-arch", false, root, new Vector3(x + .6f, 0f, 2.5f), 1.35f, 3.5f, 1.1f);
                RoomModel("18-railing", false, root, new Vector3(x + .6f, 1.34f, 2.8f), .65f, 3.5f);
            }
            RoomPlanter(root, x + 2.6f, 3f, "13-hosta-rosette", .85f, .45f);
        }

        void RoomPipeFittingSupport(Transform fitting, Transform root, float x, float y)
        {
            var assembly=new GameObject("Отвод трубы на наземном кронштейне").transform;assembly.SetParent(root,false);fitting.SetParent(assembly,true);
            Box("Латунный хомут отвода",new Vector3(x,y+.3f,5.2f),new Vector3(.13f,.65f,1.05f),_brass,assembly);
            Box("Опора хомута от пола",new Vector3(x,(y+.3f)*.5f,5.58f),new Vector3(.1f,y+.3f,.12f),_sage,assembly);
            RegisterArtSupport(assembly,false,"Отвод трубы с опорой до пола");
        }

        void RoomHeartBay(Transform root, float x, int index, bool quiet)
        {
            RoomPlanter(root, x - 2.4f, 3.8f, "11-shrub-flowering", quiet ? 1.5f : 2.35f, .68f);
            RoomPlanter(root, x + 1.4f, 4.25f, index % 2 == 0 ? "10-shrub-wide" : "11-shrub-flowering", quiet ? 1.6f : 2.65f, .72f);
            RoomPlanter(root, x + 3.2f, 3.25f, "24-lavender-cluster", 1.4f, .5f);
            RoomModel("39-root-straight", false, root, new Vector3(x - .75f, 0, 3.4f), .64f, 3.6f);
            RoomModel("40-root-curve", false, root, new Vector3(x + 1.7f, 0, 3.9f), .95f, 3.25f);
            if (index % 2 == 0) RoomModel("41-root-fork", false, root, new Vector3(x - 2.45f, 0, 4.9f), 2.35f, 2.5f);
            RoomModel("15-moss-patch", true, root, new Vector3(x + .4f, .015f, 3.1f), .23f, 1.9f);
        }

        void RoomPlanter(Transform root, float x, float z, string plant, float plantHeight, float potHeight)
        {
            var planter = new GameObject("Растение в горшке на полу").transform; planter.SetParent(root, false);
            RoomModel("22-planter-round", true, planter, new Vector3(x, 0, z), potHeight, 0f, 0f, false);
            RoomModel(plant, true, planter, new Vector3(x, potHeight * .82f, z), plantHeight, 0f, 0f, false);
            RegisterArtSupport(planter, false, "Растение и его напольный горшок");
        }

        void RoomHangingLamp(float x, float bottom, float height)
        {
            var root = new GameObject("Фонарь с видимым подвесом к балке").transform; root.SetParent(_scenery, false);
            var lamp = RoomModel("29-lamp-hanging", false, root, new Vector3(x, bottom, 3.1f), height, 0f, 0f, false);
            float top = lamp ? RoomBounds(lamp.transform).max.y - transform.position.y : bottom + height;
            RoomSuspension(root, new Vector3(x, top, 3.1f), new Vector3(x, 8.5f, 4f));
            RegisterArtSupport(root, true, "Фонарь подвешен к несущей балке");
        }

        void RoomHangingPlant(float x, string id, float height)
        {
            var root = new GameObject("Кашпо с цепью к потолочной балке").transform; root.SetParent(_scenery, false);
            var pot = RoomModel(id, true, root, new Vector3(x, 4.65f, 3.6f), height, 0f, 0f, false);
            float top = pot ? RoomBounds(pot.transform).max.y - transform.position.y : 4.65f + height;
            RoomSuspension(root, new Vector3(x, top, 3.6f), new Vector3(x, 8.5f, 4f));
            RegisterArtSupport(root, true, "Кашпо подвешено к несущей балке");
        }

        void RoomGarlandHangers(Transform garland, Transform parent, float beamY)
        {
            var bounds = RoomBounds(garland);
            foreach (float x in new[] { bounds.min.x + .12f, bounds.max.x - .12f })
            {
                var bottom = new Vector3(x - transform.position.x, bounds.max.y - transform.position.y - .04f, bounds.center.z - transform.position.z);
                RoomSuspension(parent, bottom, new Vector3(bottom.x, beamY, 5.65f));
            }
        }

        void RoomSuspension(Transform parent, Vector3 bottom, Vector3 top)
        {
            Vector3 delta = top - bottom;
            var rod = Shape(PrimitiveType.Cylinder, "Видимая латунная подвеска", (top + bottom) * .5f,
                new Vector3(.035f, delta.magnitude * .5f, .035f), _brass, parent);
            rod.transform.localRotation = Quaternion.FromToRotation(Vector3.up, delta);
            Box("Крепление подвеса к балке", top, new Vector3(.14f, .12f, .24f), _brass, parent);
        }

        bool NearRoomMechanic(LevelSpec spec, float x, float radius)
        {
            foreach (var grip in spec.GripSpots) if (Mathf.Abs(grip.X - x) < radius) return true;
            foreach (var gate in spec.Sluices) if (Mathf.Abs(gate.X - x) < radius) return true;
            foreach (var anchor in spec.Anchors) if (Mathf.Abs(anchor.X - x) < radius) return true;
            foreach (var flower in spec.Flowers) if (Mathf.Abs(flower.X - x) < radius) return true;
            return Mathf.Abs(spec.FinishX - x) < 5f;
        }

        GameObject RoomModel(string id, bool plant, Transform root, Vector3 basePoint, float height, float width = 0f, float depth = 0f, bool track = true)
        {
            var model = Model(id, plant, root, Vector3.zero, 1f);
            if (!model) { Debug.LogWarning("[N3Room] Missing authored kit model " + id); return null; }
            var bounds = RoomBounds(model.transform);
            if (bounds.size.y > .0001f) model.transform.localScale *= height / bounds.size.y;
            bounds = RoomBounds(model.transform);
            var scale = model.transform.localScale;
            if (width > 0f && bounds.size.x > .0001f) scale.x *= width / bounds.size.x;
            if (depth > 0f && bounds.size.z > .0001f) scale.z *= depth / bounds.size.z;
            model.transform.localScale = scale;
            bounds = RoomBounds(model.transform);
            Vector3 anchor = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            model.transform.position += transform.TransformPoint(basePoint) - anchor;
            if (track) RegisterArtSupport(model.transform, false, id);
            return model;
        }

        Bounds RoomBounds(Transform root)
        {
            bool has = false; Bounds bounds = default;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!has) { bounds = renderer.bounds; has = true; } else bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }
    }
}
