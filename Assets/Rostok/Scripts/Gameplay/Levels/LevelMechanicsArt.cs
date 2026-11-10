using System.Collections.Generic;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    // Art for the level mechanics is kept separate from route generation and simulation.
    public sealed partial class LevelWorldView
    {
        sealed class HookArt
        {
            public Transform Pivot, Ring;
            public float X, Y, Kick;
            public bool WasAnchored;
        }
        sealed class GustArt
        {
            public Transform Leaves, Fan;
            public Renderer Lamp;
            public float Direction;
            public GustZone Zone;
        }
        sealed class GateCutawayPart
        {
            public Renderer Solid, Ghost;
            public Material[] GhostMaterials;
        }
        sealed class GateArt
        {
            public Transform Root, Panel, Progress, Band, Handle, HandleArm, PassCenter;
            public WorldHintIcon Hint;
            public Transform[] Slats;
            public float[] Aperture;
            public Renderer Lamp;
            public float Height, OpeningTop, SlatHeight, OpenFraction, HalfHeight, Cutaway;
            public readonly List<GateCutawayPart> CutawayParts=new List<GateCutawayPart>();
        }
        readonly List<GateArt> _gateArt = new List<GateArt>();
        readonly List<Renderer> _sprinklerLamps = new List<Renderer>();
        readonly List<HookArt> _hookArt = new List<HookArt>();
        readonly List<GustArt> _gustArt = new List<GustArt>();
        readonly List<FlowerArt> _flowerArt = new List<FlowerArt>();
        AudioSource _hookAudio;
        AudioClip _hookClick;
        readonly List<Vector3> _artVertices = new List<Vector3>();
        readonly List<int> _artIndices = new List<int>();
        readonly List<Color32> _artColors = new List<Color32>();
        readonly List<Vector2> _artUvs = new List<Vector2>();
        Mesh _sprayMesh, _sprayBodyMesh, _sprayCoreMesh, _sprayHighlightMesh, _gustMesh, _glintMesh;
        Mesh _wateringBodyMesh, _wateringCoreMesh, _wateringDropsMesh;
        Texture2D _sprayDropTexture, _sprayBodyTexture;
        Material _sprayMaterial, _sprayBodyMaterial, _sprayCoreMaterial, _sprayHighlightMaterial, _sprinklerWarning;
        Material _gatePanelMaterial, _gateClosed, _gateOpen;
        Material _windMaterial, _ringMaterial, _glintMaterial;
        float _artWaterLength, _artWaterMargin;

        Material ArtTransparent(string title, Color color)
        {
            return SceneTransparent(title, color);
        }

        Material ArtSignalMaterial(string title, Color color)
        {
            // Primitive lamp / gauge meshes do not carry particle vertex streams.
            var material = Mat(title, color, .15f, .6f);
            material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", color * .7f);
            return material;
        }

        Mesh ArtDynamicMesh(string title, Material material, Transform parent = null)
        {
            var go = new GameObject(title);
            go.transform.SetParent(parent ? parent : _mechanics, false);
            var mesh = new Mesh { name = title };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _ownedMeshes.Add(mesh);
            return mesh;
        }

        void ArtBeginMesh() { _artVertices.Clear(); _artIndices.Clear(); _artColors.Clear(); _artUvs.Clear(); }
        void ArtQuad(Vector3 p, Vector3 across, Vector3 along)
        {
            int k = _artVertices.Count;
            _artVertices.Add(p - across - along); _artVertices.Add(p + across - along);
            _artVertices.Add(p + across + along); _artVertices.Add(p - across + along);
            // The particle shader multiplies material colour by vertex colour. Supply opaque
            // white and a full UV quad explicitly for procedural stream / glint geometry.
            Color32 white = new Color32(255, 255, 255, 255);
            _artColors.Add(white); _artColors.Add(white); _artColors.Add(white); _artColors.Add(white);
            _artUvs.Add(Vector2.zero); _artUvs.Add(Vector2.right); _artUvs.Add(Vector2.one); _artUvs.Add(Vector2.up);
            _artIndices.Add(k); _artIndices.Add(k + 2); _artIndices.Add(k + 1);
            _artIndices.Add(k); _artIndices.Add(k + 3); _artIndices.Add(k + 2);
        }
        void ArtEndMesh(Mesh mesh)
        {
            if (!mesh) return;
            mesh.Clear(); mesh.SetVertices(_artVertices); mesh.SetColors(_artColors); mesh.SetUVs(0, _artUvs); mesh.SetTriangles(_artIndices, 0);
            mesh.RecalculateBounds(); mesh.RecalculateNormals();
        }

        LineRenderer ArtLine(string title, Transform root, Material material, float width, int count)
        {
            var line = new GameObject(title).AddComponent<LineRenderer>();
            line.transform.SetParent(root, false); line.useWorldSpace = false;
            line.sharedMaterial = material; line.startWidth = line.endWidth = width;
            line.numCornerVertices = 3; line.numCapVertices = 3; line.positionCount = count;
            line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            return line;
        }

        void CombinePlantCrown(Transform crown)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>();
            var parts = new List<GameObject>();
            foreach (var filter in crown.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !filter.sharedMesh) continue;
                var materials = renderer.sharedMaterials;
                for (int submesh = 0; submesh < filter.sharedMesh.subMeshCount; submesh++)
                {
                    var material = materials[Mathf.Min(submesh, materials.Length - 1)];
                    if (!groups.TryGetValue(material, out var group))
                    {
                        group = new List<CombineInstance>(); groups.Add(material, group);
                    }
                    group.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = submesh, transform = crown.worldToLocalMatrix * filter.transform.localToWorldMatrix });
                }
                parts.Add(filter.gameObject);
            }
            foreach (var group in groups)
            {
                var mesh = new Mesh { name = "Объединённая геометрия механики" };
                mesh.CombineMeshes(group.Value.ToArray(), true, true); _ownedMeshes.Add(mesh);
                var go = new GameObject("Детали механики"); go.transform.SetParent(crown, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = group.Key;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (var part in parts) { part.SetActive(false); Destroy(part); }
        }

        Texture2D ArtWaterTexture(bool droplet)
        {
            const int width = 32, height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
            {
                name = droplet ? "Мягкая капля воды" : "Поперечное перо струи",
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float u = x / (width - 1f), v = y / (height - 1f);
                // A rounded head with a fine trailing tip avoids rectangular particle silhouettes.
                float radius = droplet ? .42f * Mathf.Sin(Mathf.PI * Mathf.Pow(v, .68f)) : .5f;
                float edge = Mathf.Clamp01(1f - Mathf.Abs(u - .5f) / Mathf.Max(.001f, radius));
                float alpha = Mathf.Pow(edge, droplet ? 1.1f : 1.8f);
                if (droplet) alpha *= Mathf.Pow(Mathf.Max(0f,Mathf.Sin(Mathf.PI * v)), .5f);
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            texture.SetPixels32(pixels); texture.Apply(false, true); return texture;
        }

        void ArtMakeSprinklers()
        {
            // All jets share four meshes: a soft moving body, a narrow bright core, drops and splashes.
            // The body is divided into small segments so the jet drains from the nozzle down.
            _sprayBodyMaterial = ArtTransparent("Струя: полупрозрачный поток", new Color(.43f, .79f, .93f, .35f));
            _sprayCoreMaterial = ArtTransparent("Струя: светлое водяное ядро", new Color(.78f, .95f, 1f, .76f));
            _sprayMaterial = ArtTransparent("Капли: прозрачная вода", new Color(.70f, .93f, 1f, .9f));
            _sprayHighlightMaterial = ArtTransparent("Водяные блики и брызги", new Color(1f, 1f, 1f, .96f));
            _sprayDropTexture = ArtWaterTexture(true); _sprayBodyTexture = ArtWaterTexture(false);
            _sprayBodyMaterial.SetTexture("_BaseMap", _sprayBodyTexture);
            _sprayCoreMaterial.SetTexture("_BaseMap", _sprayBodyTexture);
            _sprayMaterial.SetTexture("_BaseMap", _sprayDropTexture);
            _sprayHighlightMaterial.SetTexture("_BaseMap", _sprayDropTexture);
            _sprinklerWarning = ArtSignalMaterial("Поливалка: янтарное предупреждение", new Color(1f, .58f, .12f, 1f));
            _sprayBodyMesh = ArtDynamicMesh("Непрерывный поток поливалок", _sprayBodyMaterial);
            _sprayCoreMesh = ArtDynamicMesh("Светлое ядро падающей воды", _sprayCoreMaterial);
            _sprayMesh = ArtDynamicMesh("Плотные капли поливалок", _sprayMaterial);
            _sprayHighlightMesh = ArtDynamicMesh("Блики струи и брызги на полу", _sprayHighlightMaterial);
            foreach (var s in _spec.Sprinklers)
            {
                var holder = new GameObject("Поливалка: латунная форсунка на балке").transform;
                holder.SetParent(_mechanics, false); holder.localPosition = new Vector3(s.X, 0, 0);
                float beamY = Mathf.Max(7f, s.JetHeight + .5f);
                Box("Балка форсунки", new Vector3(0, beamY, .1f), new Vector3(1.8f, .16f, .2f), _brass, holder);
                Shape(PrimitiveType.Cylinder, "Труба от балки", new Vector3(0, (beamY + s.JetHeight + .35f) / 2, 0), new Vector3(.11f, (beamY - s.JetHeight - .35f) / 2, .11f), _brass, holder);
                ArtCeilingSuspension(holder, 0f, beamY + .08f, .1f, .65f);
                Shape(PrimitiveType.Cylinder, "Латунный патрубок", new Vector3(0, s.JetHeight + .22f, 0), new Vector3(.2f, .18f, .2f), _brass, holder);
                Shape(PrimitiveType.Cylinder, "Раструб форсунки", new Vector3(0, s.JetHeight + .04f, 0), new Vector3(s.Width * .55f, .065f, .36f), _brass, holder);
                Shape(PrimitiveType.Cylinder, "Тёмное отверстие", new Vector3(0, s.JetHeight - .025f, 0), new Vector3(s.Width * .42f, .015f, .25f), _dark, holder);
                // This housing remains legible while the warning light itself flashes before emission.
                Sphere("Корпус сигнала поливалки", new Vector3(s.Width * .36f, s.JetHeight + .25f, -.25f), Vector3.one * .23f, _dark, holder);
                CombinePlantCrown(holder);
                var lamp = Sphere("Предупреждение за 0.6 с до струи", new Vector3(s.Width * .36f, s.JetHeight + .25f, -.37f), Vector3.one * .14f, _sprinklerWarning, holder).GetComponent<Renderer>();
                lamp.enabled = false; _sprinklerLamps.Add(lamp);
                RegisterArtSupport(holder,true,"Форсунка на подвесе к потолочной балке");
            }
        }

        void ArtMakeWatering()
        {
            _watering = new GameObject("Струя полива");
            _watering.transform.SetParent(_mechanics, false);
            var pourBody=ArtTransparent("Полив: голубая струя, видимая на телефоне",new Color(.06f,.44f,.82f,.82f));
            var pourCore=ArtTransparent("Полив: светлая середина голубой струи",new Color(.7f,.95f,1f,.94f));
            pourBody.SetTexture("_BaseMap",_sprayBodyTexture);pourCore.SetTexture("_BaseMap",_sprayBodyTexture);
            _wateringBodyMesh = ArtDynamicMesh("Полив: мягкий голубой поток", pourBody, _watering.transform);
            _wateringCoreMesh = ArtDynamicMesh("Полив: светлое ядро воды", pourCore, _watering.transform);
            _wateringDropsMesh = ArtDynamicMesh("Полив: движущиеся капли и брызги", _sprayMaterial, _watering.transform);
            _watering.SetActive(false);
        }

        public void UpdateRobotWaterArt(LevelSimulation simulation)=>ArtSyncWatering(simulation);
        void ArtSyncWatering(LevelSimulation sim)
        {
            if(!_watering||sim==null)return;
            // The reaction layer evaluates the real mode, signal channel and strength band.
            // A water-mode pose without a valid watering signal must remain dry.
            _watering.SetActive(WaterJetActive);
            if(!_watering.activeSelf)return;
            Vector3 from=transform.InverseTransformPoint(WaterJetOrigin);
            Vector3 to=transform.InverseTransformPoint(WaterJetTarget);
            const int segments = 14;
            for (int layer = 0; layer < 2; layer++)
            {
                ArtBeginMesh();
                for (int i = 0; i < segments; i++)
                {
                    float a = i / (float)segments, b = (i + 1f) / segments;
                    Vector3 start = WateringPoint(from, to, a), end = WateringPoint(from, to, b);
                    Vector3 along = end - start;
                    Vector3 across = Vector3.Cross(along.normalized, Vector3.forward);
                    float ripple = 1f + .12f * Mathf.Sin(i * .9f - sim.Time * 11f);
                    float halfWidth = (layer == 0 ? .11f : .038f) * Mathf.Lerp(.7f, 1.25f, b) * ripple;
                    ArtQuad((start + end) * .5f - Vector3.forward * (layer * .012f), across * halfWidth, along * .54f);
                }
                ArtEndMesh(layer == 0 ? _wateringBodyMesh : _wateringCoreMesh);
            }
            ArtBeginMesh();
            for (int i = 0; i < 10; i++)
            {
                float phase = Mathf.Repeat(sim.Time * 1.7f + i * .137f, 1f);
                Vector3 point = WateringPoint(from, to, phase);
                point += Vector3.up * (Mathf.Sin(i * 5.7f + sim.Time * 9f) * .045f) - Vector3.forward * .035f;
                ArtQuad(point, Vector3.right * .025f, Vector3.up * .052f);
            }
            for (int i = 0; i < 6; i++)
            {
                float age = Mathf.Repeat(sim.Time * 2.2f + i * .173f, 1f);
                float side = i % 2 == 0 ? -1f : 1f;
                Vector3 point = to + new Vector3(side * (.04f + age * .22f), age * .32f - age * age * .46f, -.045f);
                float size = Mathf.Sin(age * Mathf.PI);
                ArtQuad(point, Vector3.right * (.026f * size), Vector3.up * (.045f * size));
            }
            ArtEndMesh(_wateringDropsMesh);
        }

        static Vector3 WateringPoint(Vector3 from, Vector3 to, float t)
            => Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * .13f);

        // Physical passage axis is X. The kit portal's native opening lies in XY,
        // therefore its entire frame is turned 90 degrees, putting the two jambs at
        // opposite depths. Nothing on the flight centreline remains after retraction.
        void MakeGate(float x, float y, float halfHeight)
        {
            if (!_gatePanelMaterial)
            {
                _gatePanelMaterial = Mat("Шлюз: мятная эмаль",new Color(.38f,.63f,.53f),.24f,.55f);
                _gateClosed = ArtSignalMaterial("Шлюз: янтарный сигнал",new Color(1f,.66f,.23f));
                _gateOpen = ArtSignalMaterial("Шлюз: мятный сигнал",new Color(.4f,1f,.72f));
            }
            float openingTop=y+halfHeight+.6f;
            const float clearWidth=3.35f, slatThickness=.15f;
            // Shared aperture plane; section widths follow the imported curved stone opening.
            const float grooveX=0f;
            var root=new GameObject("Шлюз: проход вдоль X через каменный портал").transform;
            root.SetParent(_mechanics,false);root.localPosition=new Vector3(x,0,0);
            var frame=new GameObject("Портал: плоскость YZ, проход вдоль X").transform;
            frame.SetParent(root,false);
            var portal=Model("19-stone-portal",false,frame,Vector3.zero,1f);
            if(portal)
            {
                ArtFitModel(portal,openingTop*1.32f,5.75f);
                var bounds=ArtGateBounds(portal.transform);
                float thickness=.82f/Mathf.Max(.01f,bounds.size.z);
                var scale=portal.transform.localScale;scale.z*=thickness;portal.transform.localScale=scale;
            }
            frame.localRotation=Quaternion.Euler(0,90,0);
            foreach(float side in new[]{-1f,1f})
            {
                float z=side*(clearWidth*.5f+.11f);
                Shape(PrimitiveType.Cylinder,"Латунная направляющая вне прохода",new Vector3(-.44f,openingTop*.5f,z),new Vector3(.13f,openingTop*.5f,.13f),_brass,root);
                ArtGateRoundedBox("Каменная пятка направляющей",root,new Vector3(grooveX,.11f,z),new Vector3(.9f,.22f,.42f),.06f,_cream);
            }
            ArtGateRoundedBox("Верхняя кассета: створка убирается внутрь",root,new Vector3(grooveX,openingTop+.22f,0),new Vector3(.66f,.44f,clearWidth+.5f),.12f,_gatePanelMaterial);
            ArtGateRoundedBox("Латунная кромка кассеты",root,new Vector3(grooveX-.35f,openingTop+.2f,0),new Vector3(.06f,.32f,clearWidth+.35f),.045f,_brass);
            var moving=new GameObject("Секционная подъемная створка").transform;moving.SetParent(root,false);moving.localPosition=Vector3.right*grooveX;
            const int slatCount=12;float slatHeight=openingTop/slatCount;
            var slats=new Transform[slatCount];
            for(int i=0;i<slatCount;i++)
            {
                var slat=new GameObject("Подъемная секция "+i).transform;slat.SetParent(moving,false);
                slat.localPosition=new Vector3(0,(i+.5f)*slatHeight,0);
                ArtGateRoundedBox("Мятная ламель",slat,Vector3.zero,new Vector3(slatThickness,slatHeight-.012f,clearWidth),.045f,_gatePanelMaterial);
                ArtGateRoundedBox("Латунный край ламели",slat,new Vector3(-.086f,-slatHeight*.38f,0),new Vector3(.025f,.035f,clearWidth-.09f),.012f,_brass);
                slats[i]=slat;
            }
            // A separate near-side instrument is readable from the gameplay camera; it is
            // fixed outside the swept robot volume rather than painted across the shutter.
            var console=new GameObject("Пульт шлюза перед порталом").transform;console.SetParent(root,false);
            console.localPosition=new Vector3(-1.08f,0,-1.22f);
            ArtGateRoundedBox("Каменный цоколь пульта",console,new Vector3(0,.1f,0),new Vector3(.82f,.2f,.68f),.075f,_cream);
            float instrumentY=Mathf.Max(.8f,y-.85f);
            Shape(PrimitiveType.Cylinder,"Латунная опора пульта",new Vector3(0,instrumentY*.5f,0),new Vector3(.15f,instrumentY*.5f,.15f),_brass,console);
            var emitter=Model("25-gate-emitter",false,console,new Vector3(.28f,0,.1f),1f);
            if(emitter)
            {
                ArtFitModel(emitter,Mathf.Max(.8f,instrumentY-.35f),.48f);
                var bounds=ArtGateBounds(emitter.transform);var scale=emitter.transform.localScale;
                scale.z*=.45f/Mathf.Max(.01f,bounds.size.z);emitter.transform.localScale=scale;
            }
            ArtGateRoundedBox("Мятный корпус прибора",console,new Vector3(0,instrumentY,0),new Vector3(1.05f,.72f,.3f),.12f,_gatePanelMaterial);
            ArtGateRoundedBox("Латунная рамка силы",console,new Vector3(0,instrumentY+.11f,-.18f),new Vector3(.94f,.26f,.075f),.055f,_brass);
            ArtGateRoundedBox("Темный фон силы",console,new Vector3(0,instrumentY+.11f,-.225f),new Vector3(.82f,.145f,.025f),.035f,_dark);
            var workingChannel=_spec.Sluices[_gateArt.Count].Channel;
            var band=Box("Нужная полоса силы",new Vector3(0,instrumentY+.11f,-.244f),new Vector3(.28f,.13f,.015f),workingChannel==Rostok.Core.ControlState.Up?_gateOpen:_gateClosed,console).transform;
            // One force track with an illuminated window and moving marker.
            var progress=Box("Прогресс удержания",new Vector3(-.4f,instrumentY+.11f,-.263f),new Vector3(.028f,.18f,.025f),_gateOpen,console).transform;
            var lamp=Sphere("Сигнал прохода",new Vector3(.39f,instrumentY+.24f,-.22f),new Vector3(.13f,.13f,.075f),_gateClosed,console).GetComponent<Renderer>();
            var handleArm=new GameObject("Телескопическая рукоятка: убирается при открытии").transform;handleArm.SetParent(root,false);
            handleArm.localPosition=new Vector3(-1.08f,y-.25f,-1.37f);
            float socketBase=instrumentY+.28f,socketTop=y-.25f;
            Shape(PrimitiveType.Cylinder,"Стойка выдвижной рукоятки над прибором",new Vector3(-1.08f,(socketBase+socketTop)*.5f,-1.37f),new Vector3(.075f,(socketTop-socketBase)*.5f,.075f),_brass,root);
            var handle=new GameObject("Ручка пульта: цель клешни").transform;handle.SetParent(handleArm,false);
            handle.localPosition=new Vector3(0,0,.86f);
            var handleRod=Shape(PrimitiveType.Cylinder,"Латунная рукоятка к клешне",new Vector3(0,0,.43f),new Vector3(.09f,.43f,.09f),_brass,handleArm);
            handleRod.transform.localRotation=Quaternion.Euler(90,0,0);
            Sphere("Мятная накладка рукоятки",handle.localPosition,new Vector3(.18f,.18f,.18f),_gatePanelMaterial,handleArm);
            var pass=new GameObject("Центр свободного прохода шлюза").transform;pass.SetParent(root,false);pass.localPosition=new Vector3(0,y,0);
            var hint=console.gameObject.AddComponent<WorldHintIcon>();hint.Target=handle;hint.Icon=HintIcons.GateBand;hint.Offset=Vector3.up*.85f;hint.Size=48;
            RegisterArtSupport(root,false,"Шлюз: каменный портал, кассета и пульт на полу");
            var art=new GateArt{Root=root,Panel=moving,Progress=progress,Band=band,Lamp=lamp,Handle=handle,HandleArm=handleArm,PassCenter=pass,Slats=slats,Height=openingTop+.12f,OpeningTop=openingTop,SlatHeight=slatHeight,HalfHeight=halfHeight};
            art.Aperture=GateAperture.Measure(root,portal?portal.transform:null,openingTop);
            ArtApplyGate(art,0,false,.35f,.65f,0);
            ArtMakeGateCutaway(art,portal?portal.transform:null);
            _gates.Add(moving);_gateArt.Add(art);
        }

        public Transform GateAssemblyRoot(int index)=>index>=0&&index<_gateArt.Count?_gateArt[index].Root:null;
        public Transform GateHandleTarget(int index)=>index>=0&&index<_gateArt.Count?_gateArt[index].Handle:null;
        public Vector3 GateDockPoint(int index)=>index>=0&&index<_gateArt.Count?_gateArt[index].PassCenter.position+Vector3.left*1.08f:transform.position;
        public Vector3 GatePassCenter(int index)=>index>=0&&index<_gateArt.Count?_gateArt[index].PassCenter.position:transform.position;
        public Bounds GatePassageBounds(int index)
        {
            if(index<0||index>=_gateArt.Count)return new Bounds();
            var art=_gateArt[index];return new Bounds(art.PassCenter.position,new Vector3(2.5f,art.HalfHeight*2f,1.4f));
        }
        public float GateVisualOpenFraction(int index)=>index>=0&&index<_gateArt.Count?_gateArt[index].OpenFraction:0f;
        public bool GateVisualPassable(int index)
        {
            if(index<0||index>=_gateArt.Count)return false;
            var art=_gateArt[index];float raised=art.OpenFraction*art.Height;
            return raised>art.PassCenter.localPosition.y+art.HalfHeight+.05f
                && art.Handle.position.z<art.PassCenter.position.z-.95f;
        }
        public void ArtPreviewGate(int index,float progress,bool open,float dt)
        {
            if(index<0||index>=_gateArt.Count)return;
            float min=_spec!=null&&index<_spec.Sluices.Count?_spec.Sluices[index].Min:.35f;
            float max=_spec!=null&&index<_spec.Sluices.Count?_spec.Sluices[index].Max:.65f;
            ArtApplyGate(_gateArt[index],progress,open,min,max,dt);
        }
        void ArtSyncGates(LevelSimulation sim,float dt)
        {
            for(int i=0;i<_gateArt.Count;i++)
            {
                bool open=sim.SluiceOpen[i];
                if(!_gateArt[i].Hint)_gateArt[i].Hint=_gateArt[i].Root.GetComponentInChildren<WorldHintIcon>();
                if(_gateArt[i].Hint)_gateArt[i].Hint.Visible=!open;
                float progress=open?1f:sim.ActiveGateIndex==i?sim.GateHoldProgress:Mathf.Clamp01(sim.SluiceProgress[i]/Mathf.Max(.01f,_spec.Sluices[i].HoldSeconds));
                float min=sim.ActiveGateIndex==i?sim.GateBandMin:_spec.Sluices[i].Min;
                float max=sim.ActiveGateIndex==i?sim.GateBandMax:_spec.Sluices[i].Max;
                ArtApplyGate(_gateArt[i],progress,open,min,max,dt);
                float distance=Robot?Mathf.Abs(Robot.transform.position.x-_gateArt[i].Root.position.x):100f;
                float visibility=Mathf.Clamp01((4.2f-distance)/1.8f);
                ArtSetGateCutaway(_gateArt[i],Mathf.MoveTowards(_gateArt[i].Cutaway,visibility,Mathf.Max(0,dt)*3f));
            }
        }
        public void ArtPreviewGateCutaway(int index,float amount)
        {if(index>=0&&index<_gateArt.Count)ArtSetGateCutaway(_gateArt[index],Mathf.Clamp01(amount));}
        void ArtApplyGate(GateArt art,float progress,bool open,float min,float max,float dt)
        {
            // The final part of a valid hold winds the lamellae into their overhead cassette.
            // Core still decides when passage is legal; the visual is already clear at release.
            float target=open?1f:Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.55f,1f,progress));
            art.OpenFraction=Mathf.MoveTowards(art.OpenFraction,target,Mathf.Max(0,dt)*3.5f);
            float lift=art.OpenFraction*art.Height;
            // The same grip that is reachable during the hold telescopes back into its
            // console before transit. A fixed reachable handle would intersect the
            // robot's real shell even though the nominal radius test was clear.
            float retreat=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.72f,1f,art.OpenFraction));
            art.HandleArm.localScale=new Vector3(1f,1f,Mathf.Lerp(1f,.14f,retreat));
            for(int i=0;i<art.Slats.Length;i++)
            {
                float lower=Mathf.Max(.29f,i*art.SlatHeight+lift),upper=Mathf.Min((i+1)*art.SlatHeight+lift,art.OpeningTop);
                float width=GateAperture.Width(art.Aperture,art.OpeningTop,lower,upper);
                bool visible=upper>lower+.003f&&width>.025f;var slat=art.Slats[i];slat.gameObject.SetActive(visible);
                if(!visible)continue;
                slat.localPosition=new Vector3(0,(lower+upper)*.5f,0);
                slat.localScale=new Vector3(1,(upper-lower)/art.SlatHeight,width/3.35f);
            }
            art.Lamp.sharedMaterial=open?_gateOpen:_gateClosed;
            float fill=open?1f:Mathf.Clamp01(progress);
            art.Progress.localScale=new Vector3(.028f,.18f,.025f);
            var pp=art.Progress.localPosition;pp.x=-.4f+fill*.8f;art.Progress.localPosition=pp;
            var bp=art.Band.localPosition;bp.x=-.41f+(min+max)*.41f;art.Band.localPosition=bp;
            art.Band.localScale=new Vector3(Mathf.Max(.02f,max-min)*.82f,.13f,.015f);
        }
        void ArtMakeGateCutaway(GateArt art,Transform portal)
        {
            if(portal)
                foreach(var filter in portal.GetComponentsInChildren<MeshFilter>())
                {
                    var renderer=filter.GetComponent<MeshRenderer>();var source=filter.sharedMesh;
                    if(!renderer||!source||!source.isReadable)continue;
                    var positions=source.vertices;var near=new List<int>[source.subMeshCount];var far=new List<int>[source.subMeshCount];int nearCount=0;
                    for(int sub=0;sub<source.subMeshCount;sub++)
                    {
                        near[sub]=new List<int>();far[sub]=new List<int>();var indices=source.GetTriangles(sub);
                        for(int i=0;i<indices.Length;i+=3)
                        {
                            Vector3 center=(positions[indices[i]]+positions[indices[i+1]]+positions[indices[i+2]])/3f;
                            center=art.Root.InverseTransformPoint(filter.transform.TransformPoint(center));
                            // Retain the solid footing and complete arch. Only the near jamb
                            // blocks the side camera's view of the physically open aperture.
                            bool cutaway=center.z<-.9f&&center.y>.32f&&center.y<art.OpeningTop;
                            var target=cutaway?near[sub]:far[sub];target.Add(indices[i]);target.Add(indices[i+1]);target.Add(indices[i+2]);
                            if(cutaway)nearCount+=3;
                        }
                    }
                    if(nearCount==0)continue;
                    var retained=Instantiate(source);retained.name=source.name+" / opaque arch and far jamb";
                    var cropped=Instantiate(source);cropped.name=source.name+" / cutaway near jamb";
                    for(int sub=0;sub<source.subMeshCount;sub++){retained.SetTriangles(far[sub],sub);cropped.SetTriangles(near[sub],sub);}
                    retained.RecalculateBounds();cropped.RecalculateBounds();_ownedMeshes.Add(retained);_ownedMeshes.Add(cropped);filter.sharedMesh=retained;
                    var solid=new GameObject("Ближняя стойка: цельный камень");solid.transform.SetParent(filter.transform,false);solid.AddComponent<MeshFilter>().sharedMesh=cropped;
                    var solidRenderer=solid.AddComponent<MeshRenderer>();solidRenderer.sharedMaterials=renderer.sharedMaterials;solidRenderer.shadowCastingMode=ShadowCastingMode.Off;
                    ArtAddGateCutawayPart(art,solidRenderer);
                }
            foreach(var renderer in art.Root.GetComponentsInChildren<MeshRenderer>())
                if(renderer.name=="Латунная направляющая вне прохода"&&art.Root.InverseTransformPoint(renderer.bounds.center).z<-.9f)
                    ArtAddGateCutawayPart(art,renderer);
        }
        void ArtAddGateCutawayPart(GateArt art,MeshRenderer solid)
        {
            var ghost=new GameObject("Ближняя стойка: мягкий разрез для видимости Ростка");ghost.transform.SetParent(solid.transform,false);
            ghost.AddComponent<MeshFilter>().sharedMesh=solid.GetComponent<MeshFilter>().sharedMesh;
            var renderer=ghost.AddComponent<MeshRenderer>();var original=solid.sharedMaterials;var materials=new Material[original.Length];
            for(int i=0;i<materials.Length;i++)
            {
                var material=new Material(original[i]){name=original[i].name+" / cutaway"};
                material.SetFloat("_Surface",1f);material.SetFloat("_Blend",0f);material.SetFloat("_ZWrite",0f);
                material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");material.DisableKeyword("_ALPHATEST_ON");material.renderQueue=3000;
                _ownedMaterials.Add(material);materials[i]=material;
            }
            renderer.sharedMaterials=materials;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.enabled=false;
            solid.shadowCastingMode=ShadowCastingMode.Off;solid.receiveShadows=false;
            art.CutawayParts.Add(new GateCutawayPart{Solid=solid,Ghost=renderer,GhostMaterials=materials});
        }
        void ArtSetGateCutaway(GateArt art,float amount)
        {
            art.Cutaway=amount;bool transparent=amount>.001f;
            foreach(var part in art.CutawayParts)
            {
                part.Solid.enabled=!transparent;part.Ghost.enabled=transparent;
                foreach(var material in part.GhostMaterials)
                {
                    var color=material.GetColor("_BaseColor");color.a=Mathf.Lerp(1f,.12f,amount);material.SetColor("_BaseColor",color);
                }
            }
        }

        Bounds ArtGateBounds(Transform root)
        {
            Bounds result=default;bool found=false;
            foreach(var renderer in root.GetComponentsInChildren<Renderer>())
            {if(!found){result=renderer.bounds;found=true;}else result.Encapsulate(renderer.bounds);}
            return result;
        }
        GameObject ArtGateRoundedBox(string title,Transform parent,Vector3 position,Vector3 size,float radius,Material material)
        {
            // Caps have their own vertices and exact +/-X normals. Sharing them with the
            // rounded side wall creates diagonal metallic highlights across an otherwise
            // flat mint panel, so the four surface regions are deliberately separated.
            radius=Mathf.Min(radius,Mathf.Min(size.y,size.z)*.48f);
            float bevel=Mathf.Min(size.x*.18f,Mathf.Min(radius*.42f,.025f));
            const int steps=5;int edgeCount=4*(steps+1);
            var contour=new List<Vector3>();var outward=new List<Vector3>();
            for(int corner=0;corner<4;corner++)
                for(int step=0;step<=steps;step++)
                {
                    float angle=(corner*90f+step*90f/steps)*Mathf.Deg2Rad;
                    float cy=(corner==0||corner==3?1:-1)*(size.y*.5f-radius);
                    float cz=(corner<2?1:-1)*(size.z*.5f-radius);
                    contour.Add(new Vector3(0,cy+Mathf.Cos(angle)*radius,cz+Mathf.Sin(angle)*radius));
                    outward.Add(new Vector3(0,Mathf.Cos(angle),Mathf.Sin(angle)));
                }
            var vertices=new List<Vector3>();var normals=new List<Vector3>();var triangles=new List<int>();
            for(int side=0;side<2;side++)
            {
                float sign=side==0?-1f:1f;int first=vertices.Count;
                vertices.Add(new Vector3(sign*size.x*.5f,0,0));normals.Add(Vector3.right*sign);
                for(int i=0;i<edgeCount;i++){vertices.Add(contour[i]-outward[i]*bevel+Vector3.right*(sign*size.x*.5f));normals.Add(Vector3.right*sign);}
                for(int i=0;i<edgeCount;i++)
                {
                    int next=(i+1)%edgeCount;
                    triangles.Add(first);triangles.Add(first+1+(side==0?next:i));triangles.Add(first+1+(side==0?i:next));
                }
            }
            // Four independent edge rings: back cap bevel, back wall, front wall,
            // front cap bevel. Smooth corner normals stay local to the rounded rim.
            int ringsStart=vertices.Count;
            for(int ring=0;ring<4;ring++)
                for(int i=0;i<edgeCount;i++)
                {
                    bool cap=ring==0||ring==3;float sign=ring<2?-1f:1f;
                    float x=sign*(size.x*.5f-(cap?0f:bevel));
                    vertices.Add(contour[i]-outward[i]*(cap?bevel:0f)+Vector3.right*x);
                    normals.Add(cap?(outward[i]+Vector3.right*sign).normalized:outward[i]);
                }
            for(int ring=0;ring<3;ring++)
                for(int i=0;i<edgeCount;i++)
                {
                    int next=(i+1)%edgeCount;int a=ringsStart+ring*edgeCount+i,b=ringsStart+ring*edgeCount+next,c=a+edgeCount,d=b+edgeCount;
                    triangles.Add(a);triangles.Add(b);triangles.Add(c);triangles.Add(b);triangles.Add(d);triangles.Add(c);
                }
            var mesh=new Mesh{name=title};mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();_ownedMeshes.Add(mesh);
            var go=new GameObject(title);go.transform.SetParent(parent,false);go.transform.localPosition=position;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;
            return go;
        }

        void ArtMakeAnchor(float x,float y)
        {
            if(!_ringMaterial)_ringMaterial=ArtTransparent("Крюк: мягкое мятное свечение",new Color(.49f,1f,.78f,.42f));
            var fixture=new GameObject("Крюк: латунное кольцо на цепи").transform;
            fixture.SetParent(_mechanics,false);fixture.localPosition=new Vector3(x,y,0);
            Box("Балка над цепью",new Vector3(0,1.55f,.1f),new Vector3(1.75f,.17f,.25f),_brass,fixture);
            ArtCeilingSuspension(fixture,y,1.64f,.1f,.68f);
            var pivot=new GameObject("Цепь и качающееся кольцо").transform;pivot.SetParent(fixture,false);pivot.localPosition=new Vector3(0,1.46f,0);
            ArtMakeChain(pivot);
            var path=new List<Vector3>();
            for(int j=0;j<=48;j++){float a=j*Mathf.PI*2/48;path.Add(new Vector3(Mathf.Cos(a)*.33f,-1.19f+Mathf.Sin(a)*.33f,0));}
            ArtTube("Цельное латунное кольцо",pivot,path,.06f,_brass);
            var target=new GameObject("GripPoint кольца").transform;target.SetParent(pivot,false);target.localPosition=new Vector3(0,-1.5f,-.025f);_anchors.Add(target);
            var ring=ArtLine("Свечение кольца рядом с Ростком",fixture,_ringMaterial,.075f,49);
            for(int j=0;j<49;j++){float a=j*Mathf.PI*2/48;ring.SetPosition(j,new Vector3(Mathf.Cos(a)*.46f,.27f+Mathf.Sin(a)*.46f,-.035f));}
            ring.gameObject.SetActive(false);
            var hint=fixture.gameObject.AddComponent<WorldHintIcon>();
            hint.Target=target;hint.Icon="hook"; // Legacy archived-level art; shipped rooms use Grip.
            hint.Offset=Vector3.up*.93f;hint.Size=48;
            RegisterArtSupport(fixture,true,"Кольцо на цепи от потолочной балки");
            _hookArt.Add(new HookArt{Pivot=pivot,Ring=ring.transform,X=x,Y=y});
        }

        void ArtFitModel(GameObject go,float height,float width=0f)
        {
            Bounds bounds=default;bool has=false;
            foreach(var r in go.GetComponentsInChildren<Renderer>()){if(!has){bounds=r.bounds;has=true;}else bounds.Encapsulate(r.bounds);}
            if(!has||bounds.size.y<.001f)return;
            Vector3 basePoint=go.transform.parent.InverseTransformPoint(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z));
            Vector3 delta=basePoint-go.transform.localPosition;
            float sy=height/bounds.size.y,sx=width>0?width/Mathf.Max(.001f,bounds.size.x):sy;
            go.transform.localScale=Vector3.Scale(go.transform.localScale,new Vector3(sx,sy,sy));
            go.transform.localPosition-=Vector3.Scale(delta,new Vector3(sx,sy,sy));
        }

        void ArtCeilingSuspension(Transform fixture, float fixtureY, float beamTop, float beamZ, float halfSpan)
        {
            // Local crossbeams put the suspension directly over the fixture.
            float ceilingY=8.5f-fixtureY,railZ=4f-fixture.localPosition.z;
            foreach(float side in new[]{-halfSpan,halfSpan})
            {
                Box("Поперечная несущая балка",new Vector3(side,ceilingY,(beamZ+railZ)*.5f),new Vector3(.20f,.22f,Mathf.Abs(beamZ-railZ)+.34f),_sage,fixture);
                var bottom=new Vector3(side,beamTop,beamZ);var top=new Vector3(side,ceilingY-.1f,beamZ);
                // Vertical thick linked chain: never a diagonal across the flight corridor.
                var source=Model("29-lamp-hanging",false,null,Vector3.zero,1f);
                var mesh=source?ArtFixtureGeometry.Named(source.transform,"_Chain"):null;
                if(mesh && top.y>bottom.y)
                {
                    var go=new GameObject("Вертикальная цепь рамы",typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(fixture,false);
                    go.GetComponent<MeshFilter>().sharedMesh=mesh.GetComponent<MeshFilter>().sharedMesh;go.GetComponent<MeshRenderer>().sharedMaterials=mesh.sharedMaterials;
                    var bounds=ArtGateBounds(go.transform);var scale=go.transform.localScale;scale.x*=.09f/bounds.size.x;scale.z*=.09f/bounds.size.z;scale.y*=(top.y-bottom.y)/bounds.size.y;go.transform.localScale=scale;
                    bounds=ArtGateBounds(go.transform);go.transform.position+=fixture.TransformPoint(bottom)-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                }
                if(source)Destroy(source);
                Box("Хомут потолочной балки",top,new Vector3(.22f,.18f,.26f),_dark,fixture);
            }
        }

        void ArtTube(string title, Transform parent, List<Vector3> path, float radius, Material material)
        {
            var vertices = new List<Vector3>(); var indices = new List<int>();
            const int sides = 8;
            for (int j = 0; j < path.Count; j++)
            {
                bool closed=(path[0]-path[path.Count-1]).sqrMagnitude<.000001f;
                Vector3 tangent=closed&&(j==0||j==path.Count-1)?path[1]-path[path.Count-2]:j==0?path[1]-path[0]:j==path.Count-1?path[j]-path[j-1]:path[j+1]-path[j-1];
                Vector3 radial = Vector3.Cross(tangent.normalized, Vector3.forward).normalized;
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.PI * 2 / sides;
                    vertices.Add(path[j] + (radial * Mathf.Cos(a) + Vector3.forward * Mathf.Sin(a)) * radius);
                    if (j == path.Count - 1) continue;
                    int v = j * sides + k, next = (j + 1) * sides + k;
                    int side = j * sides + (k + 1) % sides, nextSide = (j + 1) * sides + (k + 1) % sides;
                    indices.Add(v); indices.Add(next); indices.Add(side);
                    indices.Add(side); indices.Add(next); indices.Add(nextSide);
                }
            }
            var mesh = new Mesh { name = title }; mesh.SetVertices(vertices); mesh.SetTriangles(indices, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            _ownedMeshes.Add(mesh);
            var go = new GameObject(title); go.transform.SetParent(parent, false); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void ArtMakeChain(Transform pivot)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            const int segments = 12, sides = 6;
            for (int link = 0; link < 5; link++)
            {
                int start = vertices.Count;
                Vector3 across = link % 2 == 0 ? Vector3.right : Vector3.forward;
                Vector3 normal = Vector3.Cross(across, Vector3.up);
                for (int j = 0; j < segments; j++)
                {
                    float a = j * Mathf.PI * 2 / segments;
                    Vector3 radial = across * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    Vector3 centre = across * (Mathf.Cos(a) * .075f) + Vector3.up * (-.1f - link * .19f + Mathf.Sin(a) * .115f);
                    for (int k = 0; k < sides; k++)
                    {
                        float b = k * Mathf.PI * 2 / sides;
                        vertices.Add(centre + (radial * Mathf.Cos(b) + normal * Mathf.Sin(b)) * .018f);
                        int v = start + j * sides + k;
                        int next = start + ((j + 1) % segments) * sides + k;
                        int side = start + j * sides + (k + 1) % sides;
                        int nextSide = start + ((j + 1) % segments) * sides + (k + 1) % sides;
                        triangles.Add(v); triangles.Add(next); triangles.Add(side);
                        triangles.Add(side); triangles.Add(next); triangles.Add(nextSide);
                    }
                }
            }
            var mesh = new Mesh { name = "Пять объёмных звеньев цепи" };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); _ownedMeshes.Add(mesh);
            var go = new GameObject("Латунная цепь из пяти звеньев"); go.transform.SetParent(pivot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = _brass; renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        void ArtMakeWater(float length, float margin)
        {
            _artWaterLength = length; _artWaterMargin = margin;
            var material = WaterMaterial ? WaterMaterial : _blue;
            _water = Box("Вода каналов с рябью", new Vector3(length / 2, .08f, .6f), new Vector3(length + margin * 2, .07f, 3.4f), material, _scenery).transform;
            foreach (float z in new[] { -1.23f, 2.43f })
            {
                Box("Каменный бортик канала", new Vector3(length / 2, .13f, z), new Vector3(length + margin * 2, .3f, .22f), _cream, _scenery);
                Box("Латунная кромка бортика", new Vector3(length / 2, .29f, z), new Vector3(length + margin * 2, .055f, .24f), _brass, _scenery);
            }
            _glintMaterial = ArtTransparent("Светлые блики на воде", new Color(.75f, .95f, .91f, .37f));
            _glintMesh = ArtDynamicMesh("Течение: короткие блики вдоль воды", _glintMaterial);
        }

        void ArtMakeGusts()
        {
            _windMaterial=ArtTransparent("Порыв: светлые линии, листья и пыль",new Color(.81f,.96f,.89f,.57f));
            _gustMesh=ArtDynamicMesh("Порывы: направленный поток",_windMaterial);
            foreach(var zone in _spec.Gusts)
            {
                float x=(zone.StartX+zone.EndX)*.5f,direction=Mathf.Sign(zone.Strength);
                // Updraft fans are fixed into a floor plinth, downdrafts into a beam suspension.
                var vent=new GameObject("Источник порыва: вентиляционная решетка").transform;vent.SetParent(_mechanics,false);
                float y=direction>0?.46f:6.05f;vent.localPosition=new Vector3(x,y,.8f);
                Box("Корпус вентилятора",Vector3.zero,new Vector3(1.65f,.78f,.65f),_dark,vent);
                Box("Латунный обод вентиляции",new Vector3(0,0,-.35f),new Vector3(1.78f,.9f,.09f),_brass,vent);
                Box("Темная ниша решетки",new Vector3(0,0,-.41f),new Vector3(1.53f,.66f,.03f),_dark,vent);
                if(direction>0)Box("Фундамент вентилятора до пола",new Vector3(0,-.32f,.05f),new Vector3(1.85f,.3f,.82f),_cream,vent);
                else ArtCeilingSuspension(vent,y,.42f,.1f,.66f);
                var fan=new GameObject("Вращающиеся лопасти").transform;fan.SetParent(vent,false);fan.localPosition=new Vector3(0,0,-.44f);
                for(int i=0;i<5;i++){float a=i*72f*Mathf.Deg2Rad;var blade=Box("Лопасть",new Vector3(Mathf.Cos(a)*.2f,Mathf.Sin(a)*.2f,0),new Vector3(.47f,.1f,.045f),_modelPalette[15],fan);blade.transform.localRotation=Quaternion.Euler(0,0,a*Mathf.Rad2Deg+23f);}
                Sphere("Ось вентилятора",new Vector3(0,0,-.025f),new Vector3(.17f,.17f,.1f),_brass,fan);
                for(int i=0;i<7;i++)Box("Защитная решетка",new Vector3(-.64f+i*.21f,0,-.52f),new Vector3(.035f,.7f,.04f),_brass,vent);
                var lamp=Sphere("Сигнал раскрутки",new Vector3(.66f,.3f,-.52f),new Vector3(.12f,.12f,.07f),_gateClosed?_gateClosed:ArtSignalMaterial("Предупреждение вентилятора",new Color(1,.55f,.1f)),vent).GetComponent<Renderer>();
                lamp.enabled=false;RegisterArtSupport(vent,direction<0,"Вентилятор на фундаменте или подвесе");
                var leaves=Model("12-fern-rosette",true,_mechanics,new Vector3(x+1.3f,.05f,2.6f),1.7f);
                if(leaves){CombinePlantCrown(leaves.transform);RegisterArtSupport(leaves.transform,false,"Папоротник у вентиляции");}
                _gustArt.Add(new GustArt{Zone=zone,Leaves=leaves?leaves.transform:null,Fan=fan,Lamp=lamp,Direction=direction});
            }
        }

        void ArtSyncSprinklers(LevelSimulation sim)
        {
            if (!_sprayMesh) return;
            const float speed = 8.5f;
            ArtBeginMesh();
            foreach (var s in _spec.Sprinklers)
            {
                float travel = s.JetHeight / speed;
                const int segments = 40;
                for (int j = 0; j < segments; j++)
                {
                    float fraction = (j + .5f) / segments;
                    if (!s.IsOn(sim.Time - fraction * travel)) continue;
                    float y = s.JetHeight * (1f - fraction);
                    for (int lane = 0; lane < 5; lane++)
                    {
                        float ripple = Mathf.Sin(j * .68f + lane * 2f - sim.Time * 12f) * .018f;
                        float fan = .66f + .34f * fraction;
                        float across = (lane - 2) * s.Width * .16f * fan + ripple;
                        float width = s.Width * (.12f + .012f * Mathf.Sin(j + lane)) * fan;
                        ArtQuad(new Vector3(s.X + across, y, .08f + lane * .006f), Vector3.right * width, Vector3.up * (s.JetHeight / segments * .53f));
                    }
                }
            }
            ArtEndMesh(_sprayBodyMesh);
            ArtBeginMesh();
            foreach (var s in _spec.Sprinklers)
            {
                float travel = s.JetHeight / speed;
                const int segments = 40;
                for (int j = 0; j < segments; j++)
                {
                    float fraction = (j + .5f) / segments;
                    if (!s.IsOn(sim.Time - fraction * travel)) continue;
                    float ripple = Mathf.Sin(j * .33f - sim.Time * 6f) * .017f;
                    ArtQuad(new Vector3(s.X + ripple, s.JetHeight * (1f - fraction), .015f), Vector3.right * (.037f + .015f * fraction), Vector3.up * (s.JetHeight / segments * .53f));
                }
            }
            ArtEndMesh(_sprayCoreMesh);
            ArtBeginMesh();
            for (int i = 0; i < _spec.Sprinklers.Count; i++)
            {
                var s = _spec.Sprinklers[i];
                float travel = s.JetHeight / speed;
                const int drops = 280;
                for (int p = 0; p < drops; p++)
                {
                    float age = Mathf.Repeat(sim.Time + p * travel / drops, travel);
                    if (!s.IsOn(sim.Time - age)) continue;
                    float lateral = Mathf.Sin(p * 12.9898f) * s.Width * .47f * (.66f + .34f * age / travel);
                    float shimmer = .5f + .5f * Mathf.Sin(p * 5.31f);
                    var position = new Vector3(s.X + lateral + Mathf.Sin(age * 17f + p) * .018f, s.JetHeight - age * speed, -.05f - .025f * shimmer);
                    ArtQuad(position, Vector3.right * (.022f + .012f * shimmer), Vector3.up * (.045f + .035f * shimmer));
                }
                float phase = Mathf.Repeat(sim.Time + s.Phase, s.Period);
                bool warning = !s.IsOn(sim.Time) && phase >= s.Period - .6f;
                if (i < _sprinklerLamps.Count) _sprinklerLamps[i].enabled = warning && Mathf.Repeat(sim.Time * 5f, 1f) < .72f;
                if (!warning) continue;
                for (int p = 0; p < 12; p++)
                {
                    float fall = Mathf.Repeat(sim.Time * 2.4f + p * .17f, 1f);
                    ArtQuad(new Vector3(s.X + Mathf.Sin(p * 7.9f) * s.Width * .28f, s.JetHeight - fall * .52f, -.09f), Vector3.right * .034f, Vector3.up * .055f);
                }
            }
            ArtEndMesh(_sprayMesh);
            ArtBeginMesh();
            foreach (var s in _spec.Sprinklers)
            {
                float travel = s.JetHeight / speed;
                for (int p = 0; p < 72; p++)
                {
                    float age = Mathf.Repeat(sim.Time + p * travel / 72f, travel);
                    if (!s.IsOn(sim.Time - age)) continue;
                    float x = s.X + Mathf.Sin(p * 7.91f) * s.Width * .44f * (.66f + .34f * age / travel);
                    ArtQuad(new Vector3(x, s.JetHeight - age * speed, -.12f), Vector3.right * .016f, Vector3.up * (.055f + .025f * Mathf.Sin(p)));
                }
                for (int p = 0; p < 40; p++)
                {
                    float age = Mathf.Repeat(sim.Time * 2.5f + p * .618f, 1f);
                    if (!s.IsOn(sim.Time - travel - age * .38f)) continue;
                    float side = p % 2 == 0 ? -1f : 1f;
                    float x = s.X + Mathf.Sin(p * 3.73f) * s.Width * .36f + side * age * .70f;
                    float y = .08f + Mathf.Sin(age * Mathf.PI) * (.20f + .30f * Mathf.Repeat(p * .371f, 1f));
                    ArtQuad(new Vector3(x, y, -2.4f - .08f * Mathf.Sin(p)), new Vector3(.026f, side * .012f, 0), new Vector3(side * .017f, .035f, 0));
                }
                // Short bright ripples anchor the flow to the floor rather than a hanging dotted line.
                if (s.IsOn(sim.Time - travel))
                    for (int p = 0; p < 7; p++)
                    {
                        float spread = Mathf.Repeat(sim.Time * 1.8f + p / 7f, 1f);
                        ArtQuad(new Vector3(s.X + (p - 3) * .17f, .065f, -2.4f + spread * .04f), Vector3.right * (.07f + spread * .1f), Vector3.up * .012f);
                    }
            }
            ArtEndMesh(_sprayHighlightMesh);
        }

        void ArtSync(LevelSimulation sim, float dt)
        {
            ArtSyncSprinklers(sim);
            for(int i=0;i<_hookArt.Count;i++)
            {
                var art=_hookArt[i];bool anchored=sim.IsAnchored&&sim.ActiveAnchorIndex==i;
                if(anchored&&!art.WasAnchored){art.Kick=11f;ArtPlayHookClick();}
                art.WasAnchored=anchored;art.Kick*=Mathf.Exp(-dt*2.6f);
                art.Pivot.localRotation=Quaternion.Euler(0,0,Mathf.Sin(sim.Time*7f+i)*art.Kick+Mathf.Sin(sim.Time*1.4f+i)*.8f);
                bool nearby=sim.NearHookIndex==i||anchored;
                art.Ring.gameObject.SetActive(nearby);
                if(nearby)art.Ring.localScale=Vector3.one*(1f+Mathf.Sin(sim.Time*3f)*.04f);
            }
            if(_gustMesh)
            {
                ArtBeginMesh();
                for(int i=0;i<_gustArt.Count;i++)
                {
                    var art=_gustArt[i];bool selected=sim.ActiveGustZoneIndex==i;
                    GustPhase phase=selected?sim.CurrentGustPhase:GustPhase.None;
                    bool active=phase==GustPhase.Active,warning=phase==GustPhase.Warning;
                    float warningProgress=selected?sim.GustWarningProgress:0;
                    art.Fan.Rotate(0,0,dt*(active?1000f:warning?Mathf.Lerp(70,800,warningProgress):20));
                    art.Lamp.enabled=active||(warning&&Mathf.Repeat(sim.Time*6f,1)<.55f);
                    if(art.Leaves)art.Leaves.localRotation=Quaternion.Euler(0,0,Mathf.Sin(sim.Time*(active?7:1.3f))*(active?9:1));
                    if(!active&&!warning)continue;
                    float direction=selected?sim.GustDirection:art.Direction;
                    int count=active?96:12;
                    for(int p=0;p<count;p++)
                    {
                        float t=Mathf.Repeat(p*.618033f+sim.Time*(active?.48f:.1f),1f);
                        float x=Mathf.Lerp(art.Zone.StartX,art.Zone.EndX,Mathf.Repeat(p*.324717f,1f));
                        float y=direction>0?Mathf.Lerp(.9f,6.6f,t):Mathf.Lerp(5.58f,.6f,t);
                        float width=p%5==0?.055f:.018f;
                        Vector3 across=Vector3.right*width;
                        Vector3 along=Vector3.up*(p%5==0?.055f:.14f);
                        var point=new Vector3(x+Mathf.Sin(sim.Time*2+p)*.15f,y,.25f);
                        if(p%5==0)
                        {
                            int k=_artVertices.Count;float turn=sim.Time*4f+p;
                            Vector3 span=new Vector3(Mathf.Cos(turn)*.11f,Mathf.Sin(turn)*.07f,0);
                            _artVertices.Add(point-span);_artVertices.Add(point+Vector3.up*.095f);_artVertices.Add(point+span);
                            Color32 leaf=new Color32(122,172,100,255);_artColors.Add(leaf);_artColors.Add(leaf);_artColors.Add(leaf);
                            _artUvs.Add(Vector2.zero);_artUvs.Add(Vector2.up);_artUvs.Add(Vector2.right);
                            _artIndices.Add(k);_artIndices.Add(k+2);_artIndices.Add(k+1);
                        }
                        else if(p%7==0)
                        {
                            int start=_artColors.Count;ArtQuad(point,Vector3.right*.022f,Vector3.up*.022f);
                            for(int c=start;c<_artColors.Count;c++)_artColors[c]=new Color32(231,211,155,180);
                        }
                        else ArtQuad(point,across,along);
                    }
                }
                ArtEndMesh(_gustMesh);
            }
            ArtSyncFlowers(sim,dt);
            ArtSyncFinale(sim,dt);
            if (_glintMesh)
            {
                ArtBeginMesh();
                for (float x = -_artWaterMargin; x < _artWaterLength + _artWaterMargin; x += 1.7f)
                {
                    float drift = .34f;
                    foreach (var current in _spec.Currents) if (x >= current.StartX && x <= current.EndX) { drift = current.Drift; break; }
                    float slide = Mathf.Repeat(sim.Time * drift, 1.7f);
                    for (int z = 0; z < 3; z++)
                    {
                        float depth = -.65f + z * 1f + Mathf.Sin(x * 2.7f + z) * .19f;
                        float shimmer = .08f + .13f * (.5f + .5f * Mathf.Sin(sim.Time * 1.7f + x + z));
                        ArtQuad(new Vector3(x + slide, .123f, depth), Vector3.right * shimmer, Vector3.forward * .018f);
                    }
                }
                ArtEndMesh(_glintMesh);
            }

        }

        void ArtPlayHookClick()
        {
            if(!_hookAudio)
            {
                var go=new GameObject("Щелчок латунного кольца");go.transform.SetParent(_mechanics,false);_hookAudio=go.AddComponent<AudioSource>();_hookAudio.playOnAwake=false;_hookAudio.spatialBlend=0;_hookAudio.volume=.17f;
                const int samples=2205;var data=new float[samples];
                for(int i=0;i<samples;i++){float t=i/22050f;data[i]=(Mathf.Sin(t*14000f)+Mathf.Sin(t*21900f)*.35f)*Mathf.Exp(-t*110f)*.48f;}
                _hookClick=AudioClip.Create("Латунное кольцо: тихий щелчок",samples,1,22050,false);_hookClick.SetData(data,0);_hookAudio.clip=_hookClick;
            }
            _hookAudio.Play();
        }

        void ArtClear()
        {
            if (_sprayDropTexture) Destroy(_sprayDropTexture);
            if (_sprayBodyTexture) Destroy(_sprayBodyTexture);
            _sprayDropTexture = null; _sprayBodyTexture = null;
            _hookArt.Clear(); _gustArt.Clear(); _flowerArt.Clear(); ArtClearFinale();
            if(_hookAudio)Destroy(_hookAudio.gameObject);if(_hookClick)Destroy(_hookClick);_hookAudio=null;_hookClick=null; _gateArt.Clear(); _sprinklerLamps.Clear();
            _wateringBodyMesh = _wateringCoreMesh = _wateringDropsMesh = null;
            _sprayMesh = null; _sprayBodyMesh = null; _sprayCoreMesh = null; _sprayHighlightMesh = null; _gustMesh = null; _glintMesh = null;
            _sprayMaterial = null; _sprayBodyMaterial = null; _sprayCoreMaterial = null; _sprayHighlightMaterial = null; _sprinklerWarning = null;
            _gatePanelMaterial = null; _gateClosed = null; _gateOpen = null;
            _windMaterial = null; _ringMaterial = null; _glintMaterial = null;
        }
    }
}
