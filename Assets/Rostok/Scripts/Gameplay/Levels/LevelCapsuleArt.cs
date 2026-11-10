using System;
using System.Collections.Generic;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        enum CapsuleVisualState { Ready, Cracked, Absorbing, Taken }
        sealed class CapsuleStationArt
        {
            public Transform Root, Capsule, Target, Cracks, EmptyJar, Lid;
            public LineRenderer Halo, Progress;
            public WorldHintIcon Hint;
            public Material SeedMaterial;
            public bool Golden;
            public LineRenderer GoldenHalo;
            public CapsuleVisualState State;
            public Vector3 CapsuleHome, AbsorbFrom;
            public Quaternion LidClosedRotation;
            public float Age,Force,ProgressValue,JarHeight;
        }
        readonly List<CapsuleStationArt> _capsuleStations=new List<CapsuleStationArt>();
        Material _capsuleGlass,_capsuleHalo,_capsuleCrackMaterial,_capsuleShardMaterial,_capsuleFlashMaterial;
        Mesh _capsuleShards,_capsuleFlash;
        LevelSimulation _capsuleSimulation;
        int _capsulePreviewIndex=-1;
        float _capsulePreviewForce,_capsulePreviewProgress;
        float _capsuleFlashAge=-1f;
        public int GripStationCount=>_capsuleStations.Count;
        public Transform GripStationRoot(int index)=>index>=0&&index<_capsuleStations.Count?_capsuleStations[index].Root:null;
        public Transform GripCapsuleTarget(int index)=>index>=0&&index<_capsuleStations.Count?_capsuleStations[index].Target:null;
        public Transform GripStationTarget(int index)=>GripCapsuleTarget(index);

        void ArtMakeCapsuleStations()
        {
            ArtClearCapsuleStations();
            _capsuleGlass=SceneTransparent("Капсула: мятное стекло набора",new Color(.48f,.84f,.75f,.26f));
            _capsuleHalo=SceneTransparent("Капсула: мягкий круг зоны",new Color(.4f,1f,.77f,.22f));
            _capsuleCrackMaterial=Mat("Капсула: тонкая трещина стекла",new Color(.1f,.65f,.85f),.15f,.6f);
            _capsuleShardMaterial=SceneTransparent("Капсула: осколки мятного стекла",new Color(.68f,.96f,.9f,.68f));
            _capsuleFlashMaterial=SceneTransparent("Капсула: короткая вспышка в корпусе",new Color(1f,.87f,.4f,.9f));
            _capsuleShards=ArtDynamicMesh("Осколки капсул: общий лёгкий меш",_capsuleShardMaterial);
            _capsuleFlash=ArtDynamicMesh("Капсула: энергия поглощается корпусом",_capsuleFlashMaterial);
            var spots=_spec.GripSpots;
            for(int i=0;i<spots.Count;i++)
            {
                var spot=spots[i];
                var root=new GameObject("Хват: капсула на подставке "+(i+1)).transform;root.SetParent(_mechanics,false);root.localPosition=new Vector3(spot.X,0,-.12f);
                // A large kit jar on a broad, low circular dock. The station stays on
                // the real floor; Core route height is handled by the robot's visual docking.
                const float baseHeight=.18f,baseWidth=1.6f;
                float robotHeight=CapsuleRobotHeight();
                float jarHeight=robotHeight*.8f;
                float jarWidth=jarHeight*.78f;
                var plinth=Model("21-dock-start",false,root,Vector3.zero,1f);
                if(plinth)FitCapsuleKitPart(plinth,baseHeight,baseWidth,baseWidth,Vector3.zero);
                var capsule=new GameObject("Большая стеклянно-латунная банка семян").transform;
                capsule.SetParent(root,false);capsule.localPosition=new Vector3(0,baseHeight+.012f,0);
                var jar=Model("28-seed-jar",false,capsule,Vector3.zero,1f);
                var seed=ArtSignalMaterial("Золотое семя капсулы "+i,new Color(.9f,.63f,.2f));
                if(jar)
                {
                    ArtFitModel(jar,jarHeight,jarWidth);
                    foreach(var renderer in jar.GetComponentsInChildren<Renderer>())
                    {
                        if(renderer.name.IndexOf("Glass",StringComparison.OrdinalIgnoreCase)>=0)renderer.sharedMaterial=_capsuleGlass;
                        else if(renderer.name.IndexOf("Contents",StringComparison.OrdinalIgnoreCase)>=0)
                        {
                            var mats=renderer.sharedMaterials;for(int m=0;m<mats.Length;m++)mats[m]=seed;renderer.sharedMaterials=mats;
                        }
                        renderer.shadowCastingMode=ShadowCastingMode.Off;
                    }
                }
                var target=new GameObject("Центр хвата капсулы").transform;target.SetParent(capsule,false);target.localPosition=new Vector3(0,jarHeight*.52f,-jarWidth*.48f);
                var cracks=new GameObject("Трещины на стекле").transform;cracks.SetParent(capsule,false);
                for(int c=0;c<3;c++)
                {
                    var line=ArtLine("Разветвленная трещина",cracks,_capsuleCrackMaterial,.034f,5);
                    float x=(c-1)*jarWidth*.21f;
                    for(int p=0;p<5;p++)line.SetPosition(p,new Vector3(x+Mathf.Sin(p*2.2f+c)*jarWidth*.065f,jarHeight*(.18f+p*.14f),-jarWidth*.51f));
                }
                cracks.gameObject.SetActive(false);
                var halo=ArtLine("Мягкий круг зоны на полу",root,_capsuleHalo,.044f,65);
                halo.transform.localPosition=new Vector3(0,.024f,0);
                for(int p=0;p<65;p++){float a=p*Mathf.PI*2/64;halo.SetPosition(p,new Vector3(Mathf.Cos(a)*1.08f,0,Mathf.Sin(a)*1.08f));}
                var progress=ArtLine("Прогресс мягкого хвата",root,_capsuleHalo,.065f,0);progress.transform.localPosition=halo.transform.localPosition;
                LineRenderer goldenHalo=null;
                if(spot.Golden) {
                    var gold=SceneTransparent("Золотое семя: мягкий ореол",new Color(1f,.73f,.2f,.65f));
                    halo.sharedMaterial=gold;
                    goldenHalo=ArtLine("Особая золотая капсула",root,gold,.08f,49);
                    goldenHalo.widthCurve=AnimationCurve.Constant(0,1,1);
                    for(int g=0;g<49;g++){float angle=g*Mathf.PI*2/48;goldenHalo.SetPosition(g,new Vector3(Mathf.Cos(angle)*jarWidth*.8f,baseHeight+jarHeight*.5f+Mathf.Sin(angle)*jarHeight*.75f,-jarWidth*.55f));}
                }
                var hint=root.gameObject.AddComponent<WorldHintIcon>();hint.Target=target;hint.Icon=HintIcons.Grip;
                hint.Offset=new Vector3(.4f,jarHeight*.55f+.14f,-.1f);hint.Size=48;
                var empty=Instantiate(jar,root);empty.name="Пустой стакан с открывающейся крышкой";empty.transform.position=jar.transform.position;
                foreach(var r in empty.GetComponentsInChildren<Renderer>())if(r.name.Contains("Contents")||r.name.Contains("Emblem"))r.gameObject.SetActive(false);
                var lid=MakeCapsuleLid(empty.transform);empty.SetActive(false);
                _capsuleStations.Add(new CapsuleStationArt{Golden=spot.Golden,GoldenHalo=goldenHalo,EmptyJar=empty.transform,Lid=lid,LidClosedRotation=lid?lid.localRotation:Quaternion.identity,Root=root,Capsule=capsule,Target=target,Cracks=cracks,Halo=halo,Progress=progress,Hint=hint,SeedMaterial=seed,CapsuleHome=capsule.localPosition,JarHeight=jarHeight});
                // Match the visible jar to the Core ring; a pedestal still reaches the real floor.
                float lift=Point(spot.X,spot.Y+LevelSimulation.GripHoverOffset).y-.7f-target.position.y;
                root.localPosition+=Vector3.up*Mathf.Max(0f,lift);
                float support=root.localPosition.y;
                if(support>.02f)Shape(PrimitiveType.Cylinder,"Опора капсулы до пола",new Vector3(0,-support*.5f,.1f),new Vector3(.2f,support*.5f,.2f),_brass,root);
                RegisterArtSupport(root,false,"Банка на опоре у кольца стыковки");
            }
        }

        Transform MakeCapsuleLid(Transform jar)
        {
            var caps=ArtFixtureGeometry.Named(jar,"_Caps");if(!caps)return null;
            var filter=caps.GetComponent<MeshFilter>();var source=filter.sharedMesh;
            var top=new List<int>();var bottom=new List<int>();var vertices=source.vertices;var indices=source.triangles;
            var capBounds=caps.bounds;float split=capBounds.center.y;
            for(int i=0;i<indices.Length;i+=3)
            {
                float y=(caps.transform.TransformPoint(vertices[indices[i]]).y+caps.transform.TransformPoint(vertices[indices[i+1]]).y+caps.transform.TransformPoint(vertices[indices[i+2]]).y)/3f;
                var list=y>split?top:bottom;list.Add(indices[i]);list.Add(indices[i+1]);list.Add(indices[i+2]);
            }
            // Compact both halves. Keeping unused bottom-cap vertices in the top mesh
            // made its bounds span the entire jar, hiding the bad hinge placement.
            var lower=CapsuleMeshPart(source,bottom,"Латунное основание банки");filter.sharedMesh=lower;
            var upper=CapsuleMeshPart(source,top,"Латунная крышка банки");
            Bounds lidBounds=new Bounds();bool first=true;
            foreach(var vertex in upper.vertices)
            {var point=caps.transform.TransformPoint(vertex);if(first){lidBounds=new Bounds(point,Vector3.zero);first=false;}else lidBounds.Encapsulate(point);}
            var pivot=new GameObject("Шарнир крышки на боковом ободе банки").transform;pivot.SetParent(jar,false);
            pivot.position=new Vector3(lidBounds.max.x-.012f,lidBounds.min.y+.012f,lidBounds.center.z);
            pivot.rotation=Quaternion.identity;
            var lid=new GameObject("Крышка из той же банки",typeof(MeshFilter),typeof(MeshRenderer));lid.transform.SetParent(caps.transform.parent,false);
            lid.transform.localPosition=caps.transform.localPosition;lid.transform.localRotation=caps.transform.localRotation;lid.transform.localScale=caps.transform.localScale;
            lid.GetComponent<MeshFilter>().sharedMesh=upper;lid.GetComponent<MeshRenderer>().sharedMaterials=caps.sharedMaterials;lid.transform.SetParent(pivot,true);
            float width=lidBounds.size.x*.28f,radius=Mathf.Max(.012f,lidBounds.size.x*.035f);
            var hingePath=new List<Vector3>{jar.InverseTransformPoint(pivot.position-Vector3.forward*width),jar.InverseTransformPoint(pivot.position+Vector3.forward*width)};
            ArtTube("Латунная петля на ободе: крышка не отрывается",jar,hingePath,radius/Mathf.Max(.001f,jar.lossyScale.x),caps.sharedMaterial);
            var rimPath=new List<Vector3>();
            for(int i=0;i<=32;i++)
            {float angle=i*Mathf.PI*2/32;var point=new Vector3(lidBounds.center.x+Mathf.Cos(angle)*lidBounds.size.x*.47f,lidBounds.min.y,lidBounds.center.z+Mathf.Sin(angle)*lidBounds.size.z*.47f);rimPath.Add(jar.InverseTransformPoint(point));}
            ArtTube("Неподвижный латунный обод открытой банки",jar,rimPath,radius*.65f/Mathf.Max(.001f,jar.lossyScale.x),caps.sharedMaterial);
            // Small curved handle follows the lid; its edge remains readable on a phone.
            var handle=new List<Vector3>();
            for(int i=0;i<=12;i++){float t=i/12f;handle.Add(pivot.InverseTransformPoint(new Vector3(lidBounds.center.x+(t-.5f)*lidBounds.size.x*.30f,lidBounds.max.y+Mathf.Sin(t*Mathf.PI)*lidBounds.size.x*.12f,lidBounds.center.z)));}
            ArtTube("Тонкая ручка крышки",pivot,handle,radius*.55f/Mathf.Max(.001f,pivot.lossyScale.x),caps.sharedMaterial);
            return pivot;
        }
        Mesh CapsuleMeshPart(Mesh source,List<int> indices,string name)
        {
            var map=new Dictionary<int,int>();var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
            var sourceVertices=source.vertices;var sourceNormals=source.normals;var sourceUv=source.uv;
            foreach(int index in indices)
            {
                if(!map.TryGetValue(index,out int next))
                {next=vertices.Count;map.Add(index,next);vertices.Add(sourceVertices[index]);if(sourceNormals.Length>index)normals.Add(sourceNormals[index]);if(sourceUv.Length>index)uv.Add(sourceUv[index]);}
                triangles.Add(next);
            }
            var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);
            if(normals.Count==vertices.Count)mesh.SetNormals(normals);else mesh.RecalculateNormals();
            if(uv.Count==vertices.Count)mesh.SetUVs(0,uv);mesh.RecalculateBounds();_ownedMeshes.Add(mesh);return mesh;
        }

        float CapsuleRobotHeight()
        {
            bool found=false;Bounds bounds=default;
            if(Robot)foreach(var renderer in Robot.GetComponentsInChildren<Renderer>(true))
            {
                if(renderer is ParticleSystemRenderer||renderer is LineRenderer||renderer.bounds.size.sqrMagnitude<.000001f)continue;
                if(!found){bounds=renderer.bounds;found=true;}else bounds.Encapsulate(renderer.bounds);
            }
            // The fallback is only used by an editor fixture without a robot instance.
            return found&&bounds.size.y>.01f?bounds.size.y:1f;
        }

        void FitCapsuleKitPart(GameObject model,float height,float width,float depth,Vector3 at)
        {
            ArtFitModel(model,height,width);
            var bounds=RoomBounds(model.transform);
            if(bounds.size.z>.001f){var scale=model.transform.localScale;scale.z*=depth/bounds.size.z;model.transform.localScale=scale;}
            bounds=RoomBounds(model.transform);
            var basePoint=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            model.transform.position+=model.transform.parent.TransformPoint(at)-basePoint;
        }

        // Preview invokes the same art state and effects as the real N1 event adapter.
        public void PreviewGripState(int index,float force,float progress,float dt)
        {
            _capsulePreviewIndex=index;_capsulePreviewForce=Mathf.Clamp01(force);_capsulePreviewProgress=Mathf.Clamp01(progress);
            if(index>=0&&index<_capsuleStations.Count)UpdateCapsuleStation(_capsuleStations[index],true,_capsulePreviewForce,_capsulePreviewProgress,dt);
        }
        public void ClearGripPreview(){_capsulePreviewIndex=-1;_capsulePreviewForce=_capsulePreviewProgress=0;}
        public void NotifySeedGripped(int index)
        {
            if(index<0||index>=_capsuleStations.Count)return;var art=_capsuleStations[index];
            if(art.State==CapsuleVisualState.Absorbing||art.State==CapsuleVisualState.Taken)return;
            foreach(var renderer in art.Capsule.GetComponentsInChildren<Renderer>())renderer.enabled=false;
            if(art.EmptyJar)art.EmptyJar.gameObject.SetActive(true);
            art.AbsorbFrom=art.Capsule.position;art.Age=0;art.State=CapsuleVisualState.Absorbing;art.Cracks.gameObject.SetActive(false);art.Hint.Visible=false;
            NotifyRobotSeedGripped(index);
        }
        public void NotifyCapsuleCracked(int index)
        {
            if(index<0||index>=_capsuleStations.Count)return;var art=_capsuleStations[index];
            art.State=CapsuleVisualState.Cracked;art.Age=0;art.Cracks.gameObject.SetActive(true);art.Hint.Visible=false;
            NotifyRobotCapsuleCracked(index);
        }
        public void NotifyCapsuleRegrown(int index)
        {
            if(index<0||index>=_capsuleStations.Count)return;var art=_capsuleStations[index];
            if(art.State==CapsuleVisualState.Cracked&&art.Age<1.25f)art.Age=1.25f;
        }

        void ArtSyncCapsuleStations(LevelSimulation sim,float dt)
        {
            if(_capsuleSimulation!=sim)
            {
                UnsubscribeCapsuleEvents();
                _capsuleSimulation=sim;
                sim.SeedGripped+=NotifySeedGripped;
                sim.CapsuleCracked+=NotifyCapsuleCracked;
                sim.CapsuleRegrown+=NotifyCapsuleRegrown;
            }
            int active=sim.ActiveGripIndex,near=sim.NearGripIndex;
            var taken=sim.GripTaken;
            for(int i=0;i<_capsuleStations.Count;i++)
            {
                var art=_capsuleStations[i];
                if(taken!=null&&i<taken.Length&&taken[i]&&art.State==CapsuleVisualState.Ready)NotifySeedGripped(i);
                bool gripping=_capsulePreviewIndex==i||(sim.CurrentMode==RostokMode.Grip&&active==i);
                float force=_capsulePreviewIndex==i?_capsulePreviewForce:sim.GripForce;
                float progress=_capsulePreviewIndex==i?_capsulePreviewProgress:gripping?sim.GripProgress:near==i?sim.GripEntryProgress:0;
                UpdateCapsuleStation(art,gripping,force,progress,dt);
            }
            UpdateCapsuleParticles(dt);
        }

        void UpdateCapsuleStation(CapsuleStationArt art,bool gripping,float force,float progress,float dt)
        {
            float smooth=1f-Mathf.Exp(-Mathf.Max(0,dt)*7f);
            art.Force=Mathf.Lerp(art.Force,gripping?force:0,smooth);art.ProgressValue=Mathf.Lerp(art.ProgressValue,progress,smooth);
            art.Age+=Mathf.Max(0,dt);
            if(art.GoldenHalo){art.GoldenHalo.gameObject.SetActive(art.State==CapsuleVisualState.Ready);art.GoldenHalo.widthMultiplier=.08f*(1f+.15f*Mathf.Sin(art.Age*2f));}
            art.Halo.gameObject.SetActive(art.State!=CapsuleVisualState.Taken&&art.State!=CapsuleVisualState.Absorbing);
            art.Progress.gameObject.SetActive(gripping&&art.State==CapsuleVisualState.Ready);
            if(art.Progress.gameObject.activeSelf)
            {
                int count=Mathf.Max(2,Mathf.CeilToInt(64*art.ProgressValue));art.Progress.positionCount=count;
                for(int p=0;p<count;p++){float a=Mathf.PI*.5f-p/(float)(count-1)*Mathf.PI*2*art.ProgressValue;art.Progress.SetPosition(p,new Vector3(Mathf.Cos(a)*.94f,Mathf.Sin(a)*.94f,0));}
            }
            if(art.EmptyJar)
            {
                bool empty=art.State==CapsuleVisualState.Taken||(art.State==CapsuleVisualState.Absorbing);
                art.EmptyJar.gameObject.SetActive(empty);
                if(art.Lid)art.Lid.localRotation=art.LidClosedRotation*Quaternion.AngleAxis(Mathf.SmoothStep(0,-112f,Mathf.Clamp01(art.Age/.35f)),Vector3.forward);
            }
            if(art.State==CapsuleVisualState.Ready)
            {
                art.Capsule.gameObject.SetActive(true);art.Capsule.localPosition=art.CapsuleHome;
                art.Capsule.localScale=Vector3.Lerp(art.Capsule.localScale,new Vector3(1f-art.Force*.13f,1f+art.Force*.055f,1f-art.Force*.08f),smooth);
                art.SeedMaterial.SetColor("_EmissionColor",new Color(1f,.62f,.16f)*(art.Golden?1.8f+art.Force: .35f+art.Force*1.4f));
                art.Hint.Visible=true;
            }
            else if(art.State==CapsuleVisualState.Cracked)
            {
                art.SeedMaterial.SetColor("_EmissionColor",Color.black);
                float grow=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1f,1.5f,art.Age));
                bool initial=art.Age<.65f;
                art.Cracks.gameObject.SetActive(initial);art.Capsule.gameObject.SetActive(initial||grow>0);
                float scale=initial?Mathf.Lerp(1,.83f,art.Age/.65f):grow;
                art.Capsule.localScale=Vector3.one*Mathf.Max(.001f,scale);art.Capsule.localPosition=art.CapsuleHome+Vector3.down*(1-grow)*(initial?0:.24f);
                if(art.Age>=1.5f){art.State=CapsuleVisualState.Ready;art.Cracks.gameObject.SetActive(false);art.Hint.Visible=true;}
            }
            else if(art.State==CapsuleVisualState.Absorbing)
            {
                float t=Mathf.Clamp01(art.Age/.62f),e=1f-Mathf.Pow(1f-t,3);
                Vector3 body=Robot?Robot.transform.position+Vector3.up*.07f:art.AbsorbFrom+Vector3.up*.85f;
                art.Capsule.position=Vector3.Lerp(art.AbsorbFrom,body,e)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.18f);
                art.Capsule.localScale=Vector3.one*Mathf.Lerp(1f,.015f,e);
                art.SeedMaterial.SetColor("_EmissionColor",new Color(1f,.78f,.27f)*2f);
                if(t>=1f){art.State=CapsuleVisualState.Taken;art.Capsule.gameObject.SetActive(false);_capsuleFlashAge=0;}
            }
        }

        void UpdateCapsuleParticles(float dt)
        {
            ArtBeginMesh();
            foreach(var art in _capsuleStations)
            {
                if(art.State!=CapsuleVisualState.Cracked||art.Age>.9f)continue;
                for(int p=0;p<24;p++)
                {
                    float t=art.Age,angle=p*2.399963f;
                    Vector3 centre=art.Root.localPosition+art.CapsuleHome+new Vector3(0,art.JarHeight*.5f,-art.JarHeight*.35f);
                    Vector3 point=centre+new Vector3(Mathf.Cos(angle)*t*2.2f,Mathf.Sin(angle)*t*1.4f-1.5f*t*t,Mathf.Sin(p*3.7f)*t*.25f);
                    float size=.085f*(1f-t/.95f);int k=_artVertices.Count;
                    _artVertices.Add(point+Vector3.up*size);_artVertices.Add(point+new Vector3(-size,-size*.55f,0));_artVertices.Add(point+new Vector3(size,-size*.3f,0));
                    for(int i=0;i<3;i++){_artColors.Add(new Color32(255,255,255,(byte)(255*(1-t/.95f))));_artUvs.Add(i==0?Vector2.up:i==1?Vector2.zero:Vector2.right);}
                    _artIndices.Add(k);_artIndices.Add(k+1);_artIndices.Add(k+2);
                }
            }
            ArtEndMesh(_capsuleShards);
            ArtBeginMesh();
            if(_capsuleFlashAge>=0&&Robot)
            {
                _capsuleFlashAge+=Mathf.Max(0,dt);float t=_capsuleFlashAge/.28f;
                if(t<=1f)
                {
                    Vector3 centre=transform.InverseTransformPoint(Robot.transform.position)+Vector3.back*.42f;
                    for(int p=0;p<14;p++)
                    {
                        float a=p*Mathf.PI*2/14;Vector3 ray=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                        ArtQuad(centre+ray*(.15f+t*.4f),Vector3.Cross(ray,Vector3.forward)*(.023f*(1-t)),ray*.055f);
                    }
                }
                else _capsuleFlashAge=-1;
            }
            ArtEndMesh(_capsuleFlash);
        }

        void UnsubscribeCapsuleEvents()
        {
            if (_capsuleSimulation == null) return;
            _capsuleSimulation.SeedGripped-=NotifySeedGripped;
            _capsuleSimulation.CapsuleCracked-=NotifyCapsuleCracked;
            _capsuleSimulation.CapsuleRegrown-=NotifyCapsuleRegrown;
            _capsuleSimulation=null;
        }

        void ArtClearCapsuleStations()
        {
            UnsubscribeCapsuleEvents();_capsuleStations.Clear();
            _capsulePreviewIndex=-1;_capsuleFlashAge=-1;_capsuleShards=_capsuleFlash=null;
            _capsuleGlass=_capsuleHalo=_capsuleCrackMaterial=_capsuleShardMaterial=_capsuleFlashMaterial=null;
        }
    }
}
