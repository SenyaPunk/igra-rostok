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
                new Vector3(fullSpan, .32f, 20f), _cream, _scenery);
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
                var seam = Box("Шов каменной плиты", new Vector3(x, .008f, 1.5f), new Vector3(.018f, .012f, 18.5f), _modelPalette[6], _scenery);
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
                if (!quiet && i%8==0) RoomHangingLamp(x - 2.8f, 7.35f, .85f);
                if (!quiet && i % 8 == 4) RoomHangingPlant(x + 2.6f, heart ? "20-hanging-pot-flowers" : "19-hanging-pot-ivy", 1.05f);
                // Front plan stays below the route and is sparse enough to preserve the robot silhouette.
                if (i % 2 == 0 && !NearRoomMechanic(spec, x - 1.3f, 3.5f))
                {
                    var front = new GameObject("Передний план: низкий сад").transform; front.SetParent(_scenery, false);
                    RoomPlanter(front, x - 1.3f, -2f, heart ? "11-shrub-flowering" : water ? "13-hosta-rosette" : "12-fern-rosette", heart ? 1.15f : .8f, .42f);
                }
            }
            RoomModel("12-column-tall",false,_scenery,new Vector3(-margin+fullSpan,0,4f),8.5f,.52f,.52f);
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
                    ArtFitModel(plinth,deckTop-baseY,.76f);
                    var bounds=ArtFixtureGeometry.Bounds(plinth.transform);var scale=plinth.transform.localScale;
                    scale.z*=.76f/Mathf.Max(.001f,bounds.size.z);plinth.transform.localScale=scale;
                    RegisterArtSupport(plinth.transform);
                }
                if(plinth)foreach(var r in plinth.GetComponentsInChildren<MeshRenderer>()){var mats=r.sharedMaterials;for(int m=0;m<mats.Length;m++)mats[m]=_brass;r.sharedMaterials=mats;}
                RoomModel("21-dock-start",false,receiverAssembly,new Vector3(deckX,baseY,.1f),.16f,1.25f,1.25f);
                var receiver = MakeSoilReceiver(receiverAssembly,new Vector3(deckX,deckTop,.1f));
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
            var lintel = RoomModel("13-beam-horizontal", false, root, new Vector3(x, 8.35f, 4f), .25f, width + .1f, .36f);
            // Column lanterns carry their wall bracket, and the bracket touches the column.
            var lantern = bay%3==0 ? RoomModel("30-lamp-wall", false, root, new Vector3(x - width * .5f, 6.35f, 3.7f), 1.05f, 0f, 0f, false) : null;
            if (lantern && column)
            {
                var chainSource=Model("29-lamp-hanging",false,null,Vector3.zero,1f);
                ArtFixtureGeometry.AddLampLink(lantern.transform,chainSource);Destroy(chainSource);
                var saddle=ArtFixtureGeometry.MountLamp(lantern.transform, column.transform, Vector3.back);
                _ownedMeshes.Add(saddle.GetComponent<MeshFilter>().sharedMesh);
                RegisterArtWallMount(saddle,column.transform);
                RegisterArtWallMount(lantern.transform, saddle);
            }
            if (heart && bay%2==0)
            {
                var fixture = new GameObject("Гирлянда на подвесах к перемычке").transform; fixture.SetParent(root, false);
                var garland = RoomModel("42-vine-garland", false, fixture, new Vector3(x, 7.98f, 4f), .4f, width - .6f, 0f, false);
                if (garland) RoomGarlandHangers(garland.transform, fixture, 8.5f);
                RegisterArtSupport(fixture, true, "Гирлянда с двумя видимыми подвесами");
            }
        }

        void RoomSeedBay(Transform root, float x, int index, bool quiet)
        {
            // Alternating grounded modules every four metres; proximity in X alone
            // must never erase furniture below the flight corridor.
            RoomSeedModule(root,x-2f,index*2);
            RoomSeedModule(root,x+2f,index*2+1);
            RoomPlanter(root,x-3.2f,-2.9f,"12-fern-rosette",.38f,.24f);
        }

        void RoomSeedModule(Transform root,float x,int index)
        {
            float ceiling=_spec.Route.CenterAt(x)-_spec.Profile.CorridorHalfHeight*2f-.12f;
            int variant=index%4;
            if(variant==0)
            {
                float height=Mathf.Min(2.6f,ceiling);
                if(height>.8f)RoomSeedFurniture("32-seed-shelf",root,new Vector3(x,0,4.7f),height,2.65f);
            }
            else if(variant==1)
            {
                var bench=RoomModel("31-planting-bench",false,root,new Vector3(x,0,4.8f),1.15f,2.9f);
                float top=bench?RoomBounds(bench.transform).max.y-transform.position.y:1.15f;
                RoomModel("22-planter-round",true,root,new Vector3(x-.7f,top,4.8f),.36f);
                RoomModel("02-seedling-four",true,root,new Vector3(x-.7f,top+.29f,4.8f),.48f);
                RoomModel("28-seed-jar",false,root,new Vector3(x+.9f,top,4.8f),.48f);
            }
            else if(variant==2)
            {
                RoomModel("33-seed-crate",false,root,new Vector3(x-.7f,0,4.7f),.95f);
                RoomModel("33-seed-crate",false,root,new Vector3(x-.4f,.94f,4.7f),.66f);
                RoomPlanter(root,x+1.2f,4.8f,"24-lavender-cluster",.8f,.5f);
            }
            else RoomPlanter(root,x,4.8f,"10-shrub-wide",Mathf.Clamp(ceiling-.62f,.35f,2.0f),.62f);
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
            var circuit=new GameObject("Водяной контур: бак — нижняя магистраль — канал").transform;circuit.SetParent(root,false);
            var tank=RoomModel("35-water-tank",false,circuit,new Vector3(x-2.9f,0,4.7f),quiet?2.1f:2.8f,1.8f,1.5f,false);
            const float y=.67f,z=4.7f;
            // Feed from the real tank, then two flanged kit sections and an outlet into the canal.
            ArtTube("Выход из бака в магистраль",circuit,new List<Vector3>{new Vector3(x-2.9f,1.65f,z),new Vector3(x-1.95f,1.65f,z),new Vector3(x-1.95f,y,z)},.16f,_brass);
            for(int section=0;section<2;section++)
            {
                float start=x-1.95f+section*2.3f,end=start+2.3f;
                RoomModel("36-pipe-straight",false,circuit,new Vector3((start+end)*.5f,y-.25f,z),.5f,2.32f,.5f,false);
                foreach(float px in new[]{start,end})
                {
                    // Broad stone saddles cradle the flanges; each support reaches the floor.
                    RoomModel("11-column-short",false,circuit,new Vector3(px,0,z),y-.25f,.32f,.65f,false);
                    Shape(PrimitiveType.Cylinder,"Хомут трубы на стойке",new Vector3(px,y,z),new Vector3(.31f,.055f,.31f),_brass,circuit).transform.localRotation=Quaternion.Euler(0,0,90);
                }
            }
            ArtTube("Выпуск магистрали в канал",circuit,new List<Vector3>{new Vector3(x+2.65f,y,z),new Vector3(x+2.9f,y,z),new Vector3(x+3.1f,y,4.45f),new Vector3(x+3.1f,y,1.9f),new Vector3(x+3.1f,.02f,1.9f)},.16f,_brass);
            RoomModel("11-column-short",false,circuit,new Vector3(x+3.1f,0,3f),y-.15f,.35f,.5f,false);
            RegisterArtSupport(circuit,false,"Нижняя магистраль с баком, стойками каждые 2.3 м и выпуском в канал");
            if(index%2==0)
            {
                RoomModel("08-bridge-arch",false,root,new Vector3(x+.6f,0,2.5f),1.35f,3.5f,1.1f);
                RoomModel("18-railing",false,root,new Vector3(x+.6f,1.34f,2.8f),.65f,3.5f);
            }
            RoomPlanter(root,x-2.6f,3f,"13-hosta-rosette",.85f,.45f);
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
            RoomModel("15-moss-patch", true, root, new Vector3(x + .4f, .015f, 3.1f), .23f, 1.9f);
        }

        void RoomPlanter(Transform root, float x, float z, string plant, float plantHeight, float potHeight)
        {
            if(z>2.5f)
            {
                float clearBelow=_spec.Route.CenterAt(x)-_spec.Profile.CorridorHalfHeight*2f-.12f;
                // Trim only actual vertical intrusion, retaining low pots and foliage.
                plantHeight=Mathf.Min(plantHeight,Mathf.Max(.25f,clearBelow-potHeight*.82f));
            }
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
            var pot = RoomModel(id, true, root, new Vector3(x, 7.25f, 3.6f), height, 0f, 0f, false);
            float top = pot ? RoomBounds(pot.transform).max.y - transform.position.y : 7.25f + height;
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
            // A short local crossbeam connects back to the continuous structural rail.
            top=new Vector3(bottom.x,Mathf.Max(bottom.y+.12f,8.39f),bottom.z);
            float z=(bottom.z+4f)*.5f;
            Box("Поперечная балка подвеса",new Vector3(bottom.x,8.5f,z),new Vector3(.18f,.22f,Mathf.Abs(bottom.z-4f)+.34f),_sage,parent);
            var link=Model("29-lamp-hanging",false,null,Vector3.zero,1f);
            var chain=link?ArtFixtureGeometry.Named(link.transform,"_Chain"):null;
            if(chain)
            {
                var go=new GameObject("Вертикальная цепь от балки",typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(parent,false);
                go.GetComponent<MeshFilter>().sharedMesh=chain.GetComponent<MeshFilter>().sharedMesh;go.GetComponent<MeshRenderer>().sharedMaterials=chain.sharedMaterials;
                var bounds=RoomBounds(go.transform);var scale=go.transform.localScale;
                float length=Mathf.Max(.04f,top.y-bottom.y);scale.x*=.085f/bounds.size.x;scale.z*=.085f/bounds.size.z;scale.y*=length/bounds.size.y;go.transform.localScale=scale;
                bounds=RoomBounds(go.transform);go.transform.position+=transform.TransformPoint(new Vector3(bottom.x,bottom.y,bottom.z))-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            }
            if(link)Destroy(link);
            Box("Крепление цепи к балке",top,new Vector3(.14f,.12f,.24f),_brass,parent);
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
