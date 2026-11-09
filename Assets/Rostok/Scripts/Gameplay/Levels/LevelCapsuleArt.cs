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
            public Transform Root, Capsule, Target, Cracks;
            public LineRenderer Halo, Progress;
            public WorldHintIcon Hint;
            public Material SeedMaterial;
            public CapsuleVisualState State;
            public Vector3 CapsuleHome, AbsorbFrom;
            public float Age,Force,ProgressValue;
        }
        readonly List<CapsuleStationArt> _capsuleStations=new List<CapsuleStationArt>();
        Material _capsuleGlass,_capsuleHalo,_capsuleCrackMaterial,_capsuleShardMaterial,_capsuleFlashMaterial;
        Mesh _capsuleShards,_capsuleFlash;
        LevelSimulation _capsuleSimulation;
        IDisposable _capsuleObserver;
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
            _capsuleCrackMaterial=Mat("Капсула: тонкая трещина стекла",new Color(.07f,.25f,.2f),.15f,.6f);
            _capsuleShardMaterial=SceneTransparent("Капсула: осколки мятного стекла",new Color(.68f,.96f,.9f,.68f));
            _capsuleFlashMaterial=SceneTransparent("Капсула: короткая вспышка в корпусе",new Color(1f,.87f,.4f,.9f));
            _capsuleShards=ArtDynamicMesh("Осколки капсул: общий лёгкий меш",_capsuleShardMaterial);
            _capsuleFlash=ArtDynamicMesh("Капсула: энергия поглощается корпусом",_capsuleFlashMaterial);
            var spots=N3LevelContract.GripSpots(_spec);
            for(int i=0;i<spots.Count;i++)
            {
                var spot=spots[i];
                var root=new GameObject("Хват: капсула на подставке "+(i+1)).transform;root.SetParent(_mechanics,false);root.localPosition=new Vector3(spot.X,0,-.12f);
                float standTop=Mathf.Max(.65f,spot.Y-.38f);
                // A normal-height kit bench stands on a broad architectural landing.
                // The route height changes the landing's arch, never the furniture proportions.
                const float benchHeight=.88f,deckThickness=.24f;
                float deckTop=Mathf.Max(0f,standTop-benchHeight);
                if(deckTop>.12f)
                {
                    float archHeight=Mathf.Max(.12f,deckTop-deckThickness);
                    var arch=Model("08-bridge-arch",false,root,Vector3.zero,1f);
                    if(arch)FitCapsuleKitPart(arch,archHeight,3.2f,1.35f,new Vector3(0,0,.05f));
                    var deck=Model("04-platform-long",false,root,Vector3.zero,1f);
                    if(deck)FitCapsuleKitPart(deck,deckThickness,3.3f,1.45f,new Vector3(0,archHeight,.05f));
                }
                var bench=Model("31-planting-bench",false,root,Vector3.zero,1f);
                if(bench)FitCapsuleKitPart(bench,standTop-deckTop,1.82f,1.02f,new Vector3(0,deckTop,-.1f));
                var capsule=new GameObject("Стеклянно-латунная капсула").transform;capsule.SetParent(root,false);capsule.localPosition=new Vector3(0,standTop+.07f,-.28f);
                var jar=Model("28-seed-jar",false,capsule,Vector3.zero,1f);
                var seed=ArtSignalMaterial("Золотое семя капсулы "+i,new Color(.9f,.63f,.2f));
                if(jar)
                {
                    ArtFitModel(jar,.76f,.6f);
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
                var target=new GameObject("Центр хвата капсулы").transform;target.SetParent(capsule,false);target.localPosition=new Vector3(0,.39f,-.06f);
                var cracks=new GameObject("Трещины на стекле").transform;cracks.SetParent(capsule,false);
                for(int c=0;c<3;c++)
                {
                    var line=ArtLine("Разветвленная трещина",cracks,_capsuleCrackMaterial,.015f,5);
                    float x=(c-1)*.14f;
                    for(int p=0;p<5;p++)line.SetPosition(p,new Vector3(x+Mathf.Sin(p*2.2f+c)*.045f,.16f+p*.105f,-.315f));
                }
                cracks.gameObject.SetActive(false);
                var halo=ArtLine("Мягкая зона хвата",root,_capsuleHalo,.044f,65);halo.transform.localPosition=new Vector3(0,standTop+.41f,-.45f);
                for(int p=0;p<65;p++){float a=p*Mathf.PI*2/64;halo.SetPosition(p,new Vector3(Mathf.Cos(a)*.88f,Mathf.Sin(a)*.88f,0));}
                var progress=ArtLine("Прогресс мягкого хвата",root,_capsuleHalo,.065f,0);progress.transform.localPosition=halo.transform.localPosition;
                var hint=root.gameObject.AddComponent<WorldHintIcon>();hint.Target=target;hint.Icon=HintIcons.Grip;hint.Offset=new Vector3(.5f,.58f,-.1f);hint.Size=48;
                _capsuleStations.Add(new CapsuleStationArt{Root=root,Capsule=capsule,Target=target,Cracks=cracks,Halo=halo,Progress=progress,Hint=hint,SeedMaterial=seed,CapsuleHome=capsule.localPosition});
                RegisterArtSupport(root,false,"Капсула на фигурной подставке из набора");
            }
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
                _capsuleObserver?.Dispose();_capsuleSimulation=sim;
                _capsuleObserver=N3LevelContract.ObserveGrip(sim,NotifySeedGripped,NotifyCapsuleCracked,NotifyCapsuleRegrown);
            }
            int active=N3LevelContract.ActiveGripIndex(sim),near=N3LevelContract.NearGripIndex(sim);
            var taken=N3LevelContract.GripTaken(sim);
            for(int i=0;i<_capsuleStations.Count;i++)
            {
                var art=_capsuleStations[i];
                if(taken!=null&&i<taken.Length&&taken[i]&&art.State==CapsuleVisualState.Ready)NotifySeedGripped(i);
                bool gripping=_capsulePreviewIndex==i||(N3LevelContract.CurrentMode(sim)==1&&active==i);
                float force=_capsulePreviewIndex==i?_capsulePreviewForce:N3LevelContract.GripForce(sim);
                float progress=_capsulePreviewIndex==i?_capsulePreviewProgress:gripping?N3LevelContract.GripProgress(sim):near==i?N3LevelContract.GripEntryProgress(sim):0;
                UpdateCapsuleStation(art,gripping,force,progress,dt);
            }
            UpdateCapsuleParticles(dt);
        }

        void UpdateCapsuleStation(CapsuleStationArt art,bool gripping,float force,float progress,float dt)
        {
            float smooth=1f-Mathf.Exp(-Mathf.Max(0,dt)*7f);
            art.Force=Mathf.Lerp(art.Force,gripping?force:0,smooth);art.ProgressValue=Mathf.Lerp(art.ProgressValue,progress,smooth);
            art.Age+=Mathf.Max(0,dt);
            art.Halo.gameObject.SetActive(art.State!=CapsuleVisualState.Taken&&art.State!=CapsuleVisualState.Absorbing);
            art.Progress.gameObject.SetActive(gripping&&art.State==CapsuleVisualState.Ready);
            if(art.Progress.gameObject.activeSelf)
            {
                int count=Mathf.Max(2,Mathf.CeilToInt(64*art.ProgressValue));art.Progress.positionCount=count;
                for(int p=0;p<count;p++){float a=Mathf.PI*.5f-p/(float)(count-1)*Mathf.PI*2*art.ProgressValue;art.Progress.SetPosition(p,new Vector3(Mathf.Cos(a)*.94f,Mathf.Sin(a)*.94f,0));}
            }
            if(art.State==CapsuleVisualState.Ready)
            {
                art.Capsule.gameObject.SetActive(true);art.Capsule.localPosition=art.CapsuleHome;
                art.Capsule.localScale=Vector3.Lerp(art.Capsule.localScale,new Vector3(1f-art.Force*.13f,1f+art.Force*.055f,1f-art.Force*.08f),smooth);
                art.SeedMaterial.SetColor("_EmissionColor",new Color(1f,.62f,.16f)*(.35f+art.Force*1.4f));
                art.Hint.Visible=true;
            }
            else if(art.State==CapsuleVisualState.Cracked)
            {
                art.SeedMaterial.SetColor("_EmissionColor",Color.black);
                float grow=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1f,1.5f,art.Age));
                bool initial=art.Age<.42f;
                art.Cracks.gameObject.SetActive(initial);art.Capsule.gameObject.SetActive(initial||grow>0);
                float scale=initial?Mathf.Lerp(1,.83f,art.Age/.42f):grow;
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
                for(int p=0;p<14;p++)
                {
                    float t=art.Age,angle=p*2.399963f;
                    Vector3 centre=art.Root.localPosition+art.CapsuleHome+new Vector3(0,.4f,-.2f);
                    Vector3 point=centre+new Vector3(Mathf.Cos(angle)*t*.65f,Mathf.Sin(angle)*t*.6f-1.5f*t*t,Mathf.Sin(p*3.7f)*t*.25f);
                    float size=.04f*(1f-t/.95f);int k=_artVertices.Count;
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

        void ArtClearCapsuleStations()
        {
            _capsuleObserver?.Dispose();_capsuleObserver=null;_capsuleSimulation=null;_capsuleStations.Clear();
            _capsulePreviewIndex=-1;_capsuleFlashAge=-1;_capsuleShards=_capsuleFlash=null;
            _capsuleGlass=_capsuleHalo=_capsuleCrackMaterial=_capsuleShardMaterial=_capsuleFlashMaterial=null;
        }
    }
}
