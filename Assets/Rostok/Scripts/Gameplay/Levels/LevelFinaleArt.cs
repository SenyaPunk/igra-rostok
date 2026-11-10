using System.Collections.Generic;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        sealed class FlowerPetalMesh
        {
            public Mesh Mesh;
            public Vector3[] Open, Closed, Working;
        }
        sealed class FlowerArt
        {
            public Transform Crown, Bud;
            public int Index;
            public WorldHintIcon Hint;
            public float Bloom;
            public Bounds InteractionBounds;
            public readonly List<FlowerPetalMesh> PetalMeshes=new List<FlowerPetalMesh>();
        }
        sealed class FinalePetal
        {
            public Transform Pivot;
            public float Angle, Delay, Length, Depth, Tip;
            public bool Inner;
        }
        readonly List<FinalePetal> _finalePetals=new List<FinalePetal>();
        readonly List<Renderer> _finaleLamps=new List<Renderer>();
        Transform _finaleCrown, _finaleStem;
        readonly List<Transform> _finaleLeaves=new List<Transform>();
        WorldHintIcon _finaleHint;
        Mesh _pollenMesh;
        Material _finaleLightOff,_finaleLightOn,_finaleLanternGlass,_pollenMaterial;
        float _finaleBloom,_finaleOpening,_finaleLighting;
        readonly List<Material> _finalePetalMaterials=new List<Material>();
        readonly List<Color> _finalePetalColors=new List<Color>();
        Material _finaleCenterMaterial,_finalePlinthLight;
        public float FinaleOpenedFraction=>_finaleOpening;
        public float FinaleVisibleProgress=>_finaleBloom;

        void ArtAuthoredPlantPlinth(Transform root,float height,float width)
        {
            var stone=Model("11-column-short",false,root,Vector3.zero,1f);
            if(!stone)return;
            ArtFitModel(stone,height,width);
            var bounds=RoomBounds(stone.transform);
            if(bounds.size.z>.001f)
            {
                var scale=stone.transform.localScale;scale.z*=width*.8f/bounds.size.z;stone.transform.localScale=scale;
            }
        }

        void ArtMakeFlower(float x,float y,int index)
        {
            var root=new GameObject("Поливаемое растение в горшке "+(index+1)).transform;
            root.SetParent(_mechanics,false);root.localPosition=new Vector3(x,0,1.35f);
            // A broad authored stone tub sits directly on the floor. Its native filler
            // planting is removed so the watered species remains the only silhouette.
            const float potHeight=.76f,plantHeight=2.72f;
            var pot=Model("22-planter-round",true,root,Vector3.zero,1f);
            if(pot)
            {
                foreach(var renderer in pot.GetComponentsInChildren<Renderer>())
                    if(!renderer.name.Contains("Container")&&!renderer.name.Contains("Soil")&&!renderer.name.Contains("Trim"))
                    {renderer.gameObject.SetActive(false);if(Application.isPlaying)Destroy(renderer.gameObject);else DestroyImmediate(renderer.gameObject);}
                ArtFitModel(pot,potHeight,index%3==1?2.45f:2.1f);
                var bounds=ArtGateBounds(pot.transform);var scale=pot.transform.localScale;
                scale.z*=1.65f/Mathf.Max(.01f,bounds.size.z);pot.transform.localScale=scale;
            }
            var crown=new GameObject("Живое растение: те же лепестки от бутона до цветения").transform;crown.SetParent(root,false);
            crown.localPosition=new Vector3(0,.63f,0);
            string[] names={"03-daisy-white","11-shrub-flowering","24-lavender-cluster"};
            var plant=Model(names[index%names.Length],true,crown,Vector3.zero,1f);
            var art=new FlowerArt{Crown=crown,Index=index};
            if(plant)
            {
                ArtFitModel(plant,plantHeight,index%3==1?2.55f:0f);
                var bounds=ArtGateBounds(plant.transform);var scale=plant.transform.localScale;
                if(bounds.size.z>1.8f){scale.z*=1.8f/bounds.size.z;plant.transform.localScale=scale;}
                ArtRigAuthoredFlower(plant.transform,art,index%3==2);
                bool has=false;Bounds bloom=default;
                foreach(var renderer in plant.GetComponentsInChildren<Renderer>())
                    if(renderer.name.Contains("Petals")||renderer.name.Contains("Centers")||renderer.name.Contains("Calyx"))
                    {if(!has){bloom=renderer.bounds;has=true;}else bloom.Encapsulate(renderer.bounds);}
                art.InteractionBounds=has?bloom:ArtGateBounds(plant.transform);
            }
            var waterTarget=new GameObject("Капли на передний край раскрывающегося цветка").transform;waterTarget.SetParent(root,false);
            Bounds interaction=art.InteractionBounds;
            waterTarget.position=new Vector3(interaction.center.x,Mathf.Lerp(interaction.min.y,interaction.max.y,.62f),interaction.min.z-.14f);
            float desired=Point(x,y-.78f).y;
            float current=waterTarget.position.y;
            float delta=desired-current;
            if(delta<0f)root.localScale=new Vector3(1,Mathf.Max(.35f,(desired-Point(0,0).y)/Mathf.Max(.1f,current-Point(0,0).y)),1);
            else root.localPosition+=Vector3.up*delta;
            if(delta>.02f)Shape(PrimitiveType.Cylinder,"Опора цветка до пола",new Vector3(0,-delta*.5f,0),new Vector3(.3f,delta*.5f,.3f),_brass,root);
            interaction.center+=Vector3.up*(waterTarget.position.y-current);art.InteractionBounds=interaction;
            art.Bud=waterTarget;
            var hint=root.gameObject.AddComponent<WorldHintIcon>();hint.Target=waterTarget;hint.Icon=HintIcons.Water;hint.Offset=new Vector3(.92f,.42f,-.2f);hint.Size=56;art.Hint=hint;
            _flowers.Add(root);_flowerArt.Add(art);ArtApplyFlowerBloom(art,0f);
            RegisterArtSupport(root,false,"Крупное поливаемое растение: широкая каменная кадка на полу");
        }
        public Vector3 FlowerWaterTarget(int index)
        {
            foreach(var flower in _flowerArt)if(flower.Index==index&&flower.Bud)return flower.Bud.position;
            return transform.position;
        }
        public Bounds FlowerInteractionBounds(int index)
        {
            foreach(var flower in _flowerArt)if(flower.Index==index)return flower.InteractionBounds;
            return new Bounds(transform.position,Vector3.zero);
        }
        public Vector3 FinaleWaterTarget=>_finaleCrown?_finaleCrown.position+new Vector3(0,-.16f,-.45f):transform.position;
        public Bounds FinaleInteractionBounds=>_finaleCrown?new Bounds(_finaleCrown.position+new Vector3(0,.02f,-.12f),new Vector3(2.95f,2.95f,.95f)):new Bounds(transform.position,Vector3.zero);

        void ArtRigAuthoredFlower(Transform plant,FlowerArt art,bool lavender)
        {
            var heads=new List<Vector3>();
            foreach(var filter in plant.GetComponentsInChildren<MeshFilter>())
                if(filter.name.Contains("Calyx"))
                {
                    var vertices=filter.sharedMesh.vertices;
                    foreach(var group in ArtConnectedPetalParts(filter.sharedMesh))
                    {
                        Vector3 center=Vector3.zero;foreach(int vertex in group)center+=vertices[vertex];center/=group.Count;
                        heads.Add(plant.InverseTransformPoint(filter.transform.TransformPoint(center)));
                    }
                }
            // Calyx lobes can be separate indexed islands. Merge their nearby centres
            // into one real flower head before deriving each petal's folding hinge.
            var clusteredHeads=new List<Vector3>();
            foreach(var head in heads)
            {
                int match=-1;for(int i=0;i<clusteredHeads.Count;i++)if((clusteredHeads[i]-head).sqrMagnitude<.0016f){match=i;break;}
                if(match<0)clusteredHeads.Add(head);else clusteredHeads[match]=(clusteredHeads[match]+head)*.5f;
            }
            heads=clusteredHeads;
            foreach(var filter in plant.GetComponentsInChildren<MeshFilter>())
            {
                bool petals=filter.name.Contains("Petals"),centerMesh=filter.name.Contains("Centers")||filter.name.Contains("Pollen");
                if(!petals&&!centerMesh)continue;
                var source=filter.sharedMesh;var mesh=Instantiate(source);mesh.name=source.name+" / authored closed-to-open petals";mesh.MarkDynamic();_ownedMeshes.Add(mesh);filter.sharedMesh=mesh;
                var open=mesh.vertices;var closed=(Vector3[])open.Clone();
                foreach(var group in ArtConnectedPetalParts(mesh))
                {
                    Vector3 center=Vector3.zero;foreach(int vertex in group)center+=open[vertex];center/=group.Count;
                    Vector3 plantCenter=plant.InverseTransformPoint(filter.transform.TransformPoint(center));
                    Vector3 anchor=plantCenter;float distance=float.PositiveInfinity;
                    foreach(var head in heads){float d=(head-plantCenter).sqrMagnitude;if(d<distance){distance=d;anchor=head;}}
                    // Tilt the authored flower head toward the side camera, keeping its
                    // stem/calyx hinge fixed. Otherwise the open daisy only shows its underside.
                    if(!lavender)
                        foreach(int vertex in group)
                        {
                            Vector3 point=plant.InverseTransformPoint(filter.transform.TransformPoint(open[vertex]));
                            point=anchor+Quaternion.AngleAxis(-42f,Vector3.right)*(point-anchor);
                            open[vertex]=filter.transform.InverseTransformPoint(plant.TransformPoint(point));
                        }
                    Vector3 pivot=filter.transform.InverseTransformPoint(plant.TransformPoint(anchor));
                    Vector3 radial=center-pivot;radial.y=0;
                    Quaternion fold=radial.sqrMagnitude>.000001f?Quaternion.AngleAxis(76f,Vector3.Cross(radial.normalized,Vector3.up)):Quaternion.identity;
                    foreach(int vertex in group)
                    {
                        if(lavender){var delta=open[vertex]-center;closed[vertex]=center+new Vector3(delta.x*.42f,delta.y*.8f,delta.z*.42f);}
                        else if(centerMesh)closed[vertex]=pivot+(open[vertex]-pivot)*.48f;
                        else closed[vertex]=pivot+fold*(open[vertex]-pivot);
                    }
                }
                art.PetalMeshes.Add(new FlowerPetalMesh{Mesh=mesh,Open=open,Closed=closed,Working=new Vector3[open.Length]});
            }
        }
        List<List<int>> ArtConnectedPetalParts(Mesh mesh)
        {
            int count=mesh.vertexCount;var links=new List<int>[count];for(int i=0;i<count;i++)links[i]=new List<int>();
            var triangles=mesh.triangles;
            for(int i=0;i<triangles.Length;i+=3)
            {int a=triangles[i],b=triangles[i+1],c=triangles[i+2];links[a].Add(b);links[b].Add(a);links[b].Add(c);links[c].Add(b);links[c].Add(a);links[a].Add(c);}
            var visited=new bool[count];var result=new List<List<int>>();var pending=new Stack<int>();
            for(int i=0;i<count;i++)
            {
                if(visited[i])continue;var part=new List<int>();pending.Push(i);visited[i]=true;
                while(pending.Count>0){int v=pending.Pop();part.Add(v);foreach(int next in links[v])if(!visited[next]){visited[next]=true;pending.Push(next);}}
                result.Add(part);
            }
            return result;
        }
        void ArtApplyFlowerBloom(FlowerArt art,float progress)
        {
            float raw=Mathf.Clamp01(progress);float p=Mathf.SmoothStep(0f,1f,raw);art.Bloom=raw;
            foreach(var petals in art.PetalMeshes)
            {
                for(int i=0;i<petals.Working.Length;i++)petals.Working[i]=Vector3.LerpUnclamped(petals.Closed[i],petals.Open[i],p);
                petals.Mesh.vertices=petals.Working;petals.Mesh.RecalculateNormals();petals.Mesh.RecalculateBounds();
            }
        }
        public void PreviewFlower(int index,float progress)
        {foreach(var flower in _flowerArt)if(flower.Index==index)ArtApplyFlowerBloom(flower,progress);}
        void ArtSyncFlowers(LevelSimulation sim,float dt)
        {
            foreach(var art in _flowerArt)
            {
                bool watered=art.Index<sim.FlowerWatered.Length&&sim.FlowerWatered[art.Index];
                if(art.Hint)art.Hint.Visible=!watered;
                float progress=art.Index<sim.FlowerProgress.Length?Mathf.Clamp01(sim.FlowerProgress[art.Index]/Mathf.Max(.1f,_spec.Flowers[art.Index].HoldSeconds)):0f;
                float target=watered?1f:Mathf.Max(.025f,progress*.96f);
                float next=Mathf.MoveTowards(art.Bloom,target,Mathf.Max(0,dt)*1.8f);
                if(Mathf.Abs(next-art.Bloom)>.0001f)ArtApplyFlowerBloom(art,next);
            }
        }

        void ArtMakeFinalPlant(float x,float y)
        {
            var root=new GameObject("Сердце оранжереи: большое растение на постаменте").transform;
            root.SetParent(_mechanics,false);root.localPosition=new Vector3(x+.15f,0,.65f);
            // Its roots, pot and the actual floor remain one connected assembly.
            ArtAuthoredPlantPlinth(root,1.01f,2.6f);
            // Warm inlay follows the authored stone seat; no point light or shadow pass.
            _finalePlinthLight=ArtSignalMaterial("Сердце: мягкий свет латунного основания",new Color(.94f,.56f,.19f));
            var inlay=new List<Vector3>();
            for(int n=0;n<=64;n++){float a=n*Mathf.PI*2/64;inlay.Add(new Vector3(Mathf.Cos(a)*1.1f,1.025f,Mathf.Sin(a)*.83f));}
            ArtTube("Латунная подсвеченная вставка постамента",root,inlay,.035f,_finalePlinthLight);
            var glowVertices=new List<Vector3>{new Vector3(0,.025f,0)};var glowColors=new List<Color>{Color.white};var glowIndices=new List<int>();
            for(int n=0;n<48;n++){float a=n*Mathf.PI*2/48;glowVertices.Add(new Vector3(Mathf.Cos(a)*1.85f,.025f,Mathf.Sin(a)*1.4f));glowColors.Add(new Color(1,1,1,0));glowIndices.AddRange(new[]{0,n+1,(n+1)%48+1});}
            var glowMesh=new Mesh{name="Мягкий свет под финальной кадкой"};glowMesh.SetVertices(glowVertices);glowMesh.SetColors(glowColors);glowMesh.SetTriangles(glowIndices,0);glowMesh.RecalculateNormals();_ownedMeshes.Add(glowMesh);
            var plinthGlow=new GameObject("Тёплая подсветка каменного постамента",typeof(MeshFilter),typeof(MeshRenderer));plinthGlow.transform.SetParent(root,false);plinthGlow.GetComponent<MeshFilter>().sharedMesh=glowMesh;
            plinthGlow.GetComponent<MeshRenderer>().sharedMaterial=SceneTransparent("Мягкое свечение пола под Сердцем",new Color(1,.64f,.24f,.19f));plinthGlow.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            var pot=Model("22-planter-round",true,root,new Vector3(0,1.01f,0),1f);if(pot)ArtFitModel(pot,.68f,1.9f);
            // One botanical stem, without crossed secondary roots or a competing flower crown.
            _finaleStem=new GameObject("Один плавно изогнутый стебель").transform;_finaleStem.SetParent(root,false);
            _finaleStem.localPosition=new Vector3(0,1.48f,.08f);
            var stemPath=new List<Vector3>();
            for(int i=0;i<=24;i++)
            {
                float t=i/24f;
                stemPath.Add(new Vector3(-.20f*Mathf.Sin(t*Mathf.PI),t*2.32f,-.36f*t*t));
            }
            ArtTube("Плавный стебель из кадки",_finaleStem,stemPath,.145f,_sage);
            var leafMesh=ArtPetalMesh("Крупный лист с центральным сгибом",1.05f,.28f);
            for(int i=0;i<3;i++)
            {
                float t=.23f+i*.23f,side=i%2==0?-1:1;
                var leaf=new GameObject("Лист стебля "+i,typeof(MeshFilter),typeof(MeshRenderer));leaf.transform.SetParent(_finaleStem,false);
                leaf.transform.localPosition=new Vector3(-.20f*Mathf.Sin(t*Mathf.PI),t*2.32f,-.36f*t*t);
                leaf.transform.localRotation=Quaternion.Euler(-18f,0,side*58f);
                leaf.GetComponent<MeshFilter>().sharedMesh=leafMesh;leaf.GetComponent<MeshRenderer>().sharedMaterial=_sage;
                leaf.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;_finaleLeaves.Add(leaf.transform);
            }
            // The crown is in world-local coordinates, so the water jet can target its centre.
            _finaleCrown=new GameObject("Сердце: раскрывающаяся корона").transform;_finaleCrown.SetParent(root,false);
            _finaleCrown.localPosition=new Vector3(0,3.8f,-.28f);
            _finaleHint=root.gameObject.AddComponent<WorldHintIcon>();_finaleHint.Target=_finaleCrown;_finaleHint.Icon=HintIcons.Water;_finaleHint.Offset=new Vector3(1.65f,.45f,-.3f);
            var petalOuter=Mat("Сердце: насыщенные розово-коралловые лепестки",new Color(.98f,.31f,.43f),0,.36f);
            var petalInner=Mat("Сердце: тёплые персиковые внутренние лепестки",new Color(1f,.54f,.32f),0,.38f);
            var petalRose=Mat("Сердце: розовый оттенок внешнего слоя",new Color(.90f,.24f,.46f),0,.36f);
            foreach(var material in new[]{petalOuter,petalInner,petalRose}){_finalePetalMaterials.Add(material);_finalePetalColors.Add(material.color);}
            var petalMesh=ArtPetalMesh("Сердце: изогнутый лепесток с прожилкой",1.25f,.245f);
            var veinMaterial=Mat("Сердце: тонкая розовая прожилка",new Color(.72f,.29f,.28f),0,.32f);
            var veinPath=new List<Vector3>();
            for(int step=0;step<=10;step++){float t=.1f+step*.075f;veinPath.Add(new Vector3(0,t*1.25f,-.214f*Mathf.Sin(t*Mathf.PI)-.006f));}
            var veinTemplate=new GameObject("Образец прожилки лепестка").transform;veinTemplate.SetParent(root,false);ArtTube("Тонкая прожилка",veinTemplate,veinPath,.006f,veinMaterial);
            var veinMesh=veinTemplate.GetComponentInChildren<MeshFilter>().sharedMesh;veinTemplate.gameObject.SetActive(false);if(Application.isPlaying)Destroy(veinTemplate.gameObject);else DestroyImmediate(veinTemplate.gameObject);
            for(int ring=0;ring<2;ring++)
            {
                int count=ring==0?9:6;
                for(int p=0;p<count;p++)
                {
                    float a=p*360f/count+ring*18f+Mathf.Sin(p*2.37f)*3.5f;
                    var pivot=new GameObject("Лепесток сердца "+ring+"."+p).transform;pivot.SetParent(_finaleCrown,false);
                    var face=new GameObject("Живой лепесток");face.transform.SetParent(pivot,false);face.transform.localScale=Vector3.one*(ring==0?1.12f:.7f);
                    face.AddComponent<MeshFilter>().sharedMesh=petalMesh;var renderer=face.AddComponent<MeshRenderer>();renderer.sharedMaterial=ring==0?(p%3==0?petalRose:petalOuter):petalInner;renderer.shadowCastingMode=ShadowCastingMode.Off;
                    var vein=new GameObject("Прожилка раскрывающегося лепестка");vein.transform.SetParent(face.transform,false);vein.AddComponent<MeshFilter>().sharedMesh=veinMesh;
                    var veinRenderer=vein.AddComponent<MeshRenderer>();veinRenderer.sharedMaterial=veinMaterial;veinRenderer.shadowCastingMode=ShadowCastingMode.Off;
                    _finalePetals.Add(new FinalePetal{Pivot=pivot,Angle=a,Delay=(ring==0?.02f:.35f)+p*.018f,Inner=ring==1,Length=.95f+Mathf.Sin(p*2.19f+ring)*.07f,Depth=ring==0?.065f:-.11f,Tip=Mathf.Sin(p*1.7f+ring)*5f});
                }
            }
            var calyx=Model("13-hosta-rosette",true,_finaleCrown,new Vector3(0,-.4f,.17f),1f);
            if(calyx){ArtFitModel(calyx,.42f,1.05f);CombinePlantCrown(calyx.transform);}
            var darkCenter=Mat("Сердце: тёплая янтарная сердцевина",new Color(.48f,.20f,.055f),0,.38f);
            _finaleCenterMaterial=darkCenter;darkCenter.EnableKeyword("_EMISSION");
            var stamens=new GameObject("Тычинки и пыльники сердца").transform;stamens.SetParent(_finaleCrown,false);
            Sphere("Золотая сердцевина",new Vector3(0,0,-.14f),new Vector3(.43f,.43f,.18f),darkCenter,stamens);
            for(int stamen=0;stamen<9;stamen++)
            {
                float a=stamen*2.399963f,r=.2f+(stamen%3)*.028f;
                Vector3 end=new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,-.3f-(stamen%2)*.04f);
                ArtTube("Тонкая тычинка",stamens,new List<Vector3>{new Vector3(0,0,-.15f),end},.012f,_modelPalette[5]);
                Sphere("Пыльник",end,Vector3.one*.065f,_modelPalette[7],stamens);
            }
            CombinePlantCrown(stamens);
            _finaleLightOff=Mat("Сердце: пока не зажегшееся стекло",new Color(.28f,.34f,.2f),.1f,.5f);
            _finaleLightOn=ArtSignalMaterial("Сердце: теплый свет гирлянд",new Color(1f,.78f,.28f));
            for(int side=-1;side<=1;side+=2)
            {
                var stringRoot=new GameObject("Гирлянда сердца на потолочной балке").transform;stringRoot.SetParent(_mechanics,false);stringRoot.localPosition=new Vector3(x+side*2.75f,0,2.4f);
                float half=2.5f,top=7.55f;
                Box("Поперечина гирлянды",new Vector3(0,top,0),new Vector3(5.2f,.13f,.16f),_brass,stringRoot);
                ArtCeilingSuspension(stringRoot,0,top+.07f,0,half);
                var cable=ArtLine("Провод с провисом",stringRoot,_dark,.026f,25);
                for(int p=0;p<25;p++){float t=p/24f;float px=Mathf.Lerp(-half,half,t);cable.SetPosition(p,new Vector3(px,top-.75f*Mathf.Sin(t*Mathf.PI),0));}
                for(int p=0;p<7;p++)
                {
                    float t=(p+.5f)/7f;float px=Mathf.Lerp(-half,half,t),py=top-.75f*Mathf.Sin(t*Mathf.PI);
                    Box("Патрон лампы на проводе",new Vector3(px,py-.045f,0),new Vector3(.075f,.11f,.075f),_brass,stringRoot);
                    _finaleLamps.Add(Sphere("Лампочка кульминации",new Vector3(px,py-.17f,0),new Vector3(.14f,.2f,.14f),_finaleLightOff,stringRoot).GetComponent<Renderer>());
                }
                RegisterArtSupport(stringRoot,true,"Гирлянда на подвесах к потолку");
            }
            _finaleLanternGlass=ArtSignalMaterial("Сердце: загорающееся стекло подвесных фонарей",new Color(.22f,.28f,.17f));
            _finaleLanternGlass.SetColor("_EmissionColor",Color.black);
            for(int side=-1;side<=1;side+=2)
            {
                var lanternRoot=new GameObject("Финальный фонарь на цепи "+side).transform;lanternRoot.SetParent(_mechanics,false);lanternRoot.localPosition=new Vector3(x+side*3.5f,0,1.45f);
                const float baseY=5.6f,lampHeight=.92f,barY=7.2f;
                var authoredLamp=Model("29-lamp-hanging",false,lanternRoot,new Vector3(0,baseY,0),1f);
                if(authoredLamp)
                {
                    ArtFitModel(authoredLamp,lampHeight,.72f);
                    foreach(var renderer in authoredLamp.GetComponentsInChildren<Renderer>())
                    {
                        var materials=renderer.sharedMaterials;
                        for(int m=0;m<materials.Length;m++)
                        {
                            // Replace the authored glass panels with a shared controllable lantern glass.
                            var color=materials[m].color;
                            if(color.r>.7f&&color.g>.68f&&color.b>.5f)materials[m]=_finaleLanternGlass;
                        }
                        renderer.sharedMaterials=materials;
                    }
                }
                Box("Поперечина фонаря",new Vector3(0,barY,0),new Vector3(.72f,.13f,.2f),_brass,lanternRoot);
                ArtCeilingSuspension(lanternRoot,0,barY+.07f,0,.27f);
                var chain=new GameObject("Цепь фонаря от поперечины").transform;chain.SetParent(lanternRoot,false);chain.localPosition=new Vector3(0,barY-.06f,0);chain.localScale=new Vector3(.85f,.85f,.85f);ArtMakeChain(chain);
                var glow=Sphere("Гаснущее и загорающееся стекло фонаря",new Vector3(0,baseY+.36f,-.09f),new Vector3(.36f,.53f,.24f),_finaleLightOff,lanternRoot).GetComponent<Renderer>();
                _finaleLamps.Add(glow);
                RegisterArtSupport(lanternRoot,true,"Финальный фонарь на цепи от балки");
            }
            _pollenMaterial=ArtTransparent("Золотая пыльца сердца",new Color(1f,.86f,.37f,.72f));
            _pollenMesh=ArtDynamicMesh("Пыльца вокруг раскрывающегося сердца",_pollenMaterial);
            RegisterArtSupport(root,false,"Сердце: чаша со стеблями на постаменте");
            ArtApplyFinalePetals(0,0,0);
        }

        Mesh ArtPetalMesh(string name,float length,float width)
        {
            const int rows=12,columns=8;
            var vertices=new List<Vector3>();var triangles=new List<int>();var uv=new List<Vector2>();
            for(int y=0;y<=rows;y++)
            {
                float t=y/(float)rows;float w=width*Mathf.Pow(Mathf.Max(0f,Mathf.Sin(Mathf.PI*t)),.65f);
                for(int x=0;x<=columns;x++)
                {
                    float u=x/(float)columns*2f-1f;
                    vertices.Add(new Vector3(u*w,t*length,-.19f*Mathf.Sin(t*Mathf.PI)+u*u*.10f-.024f*Mathf.Exp(-u*u*22f)*Mathf.Sin(t*Mathf.PI)));uv.Add(new Vector2((u+1)*.5f,t));
                    if(y==rows||x==columns)continue;int k=y*(columns+1)+x;
                    triangles.Add(k);triangles.Add(k+columns+1);triangles.Add(k+1);triangles.Add(k+1);triangles.Add(k+columns+1);triangles.Add(k+columns+2);

                }
            }
            // Back faces use separate vertices, preserving opposite normals for opaque two-sided petals.
            int vertexCount=vertices.Count,indexCount=triangles.Count;
            for(int i=0;i<vertexCount;i++){vertices.Add(vertices[i]);uv.Add(uv[i]);}
            for(int i=0;i<indexCount;i+=3){triangles.Add(triangles[i+2]+vertexCount);triangles.Add(triangles[i+1]+vertexCount);triangles.Add(triangles[i]+vertexCount);}
            var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();_ownedMeshes.Add(mesh);return mesh;
        }

        // Each authored petal keeps its final size. Only the hinge and its lateral curl
        // change: swelling precedes an outer-to-inner wave, with a small elastic settle.
        void ArtApplyFinalePetals(float progress,float opening,float time)
        {
            // The bud takes colour and volume on each dose. Petal opening is a separate
            // presentation clock, started only by Core's completed third dose.
            float swell=Mathf.SmoothStep(0,1,Mathf.Clamp01(progress));
            float straighten=Mathf.SmoothStep(0,1,progress);
            float sway=opening>.97f?Mathf.Sin(time*.85f)*.8f:0f;
            if(_finaleStem)_finaleStem.localRotation=Quaternion.Euler(0,0,Mathf.Lerp(-4f,0f,straighten)+sway*.35f);
            if(_finaleCrown)
            {
                Vector3 tip=new Vector3(0,2.32f,-.36f);
                _finaleCrown.position=_finaleStem.TransformPoint(tip);
                _finaleCrown.localRotation=Quaternion.Euler(Mathf.Lerp(12f,0,straighten),Mathf.Lerp(-12f,0,straighten),sway);
            }
            foreach(var petal in _finalePetals)
            {
                float t=Mathf.Clamp01((opening-petal.Delay)/(1f-petal.Delay));
                float p=t*t*(3-2*t);
                // Zero at both ends; a gentle late overshoot, followed by a return.
                float overshoot=Mathf.Sin(t*Mathf.PI)*Mathf.Exp(-Mathf.Pow((t-.8f)*5f,2))*.055f;
                float a=petal.Angle*Mathf.Deg2Rad;
                Vector3 radial=new Vector3(-Mathf.Sin(a),Mathf.Cos(a),0);
                var closed=new Vector3(Mathf.Cos(a)*(.075f+swell*.045f),0,Mathf.Sin(a)*(.075f+swell*.045f));
                petal.Pivot.localPosition=Vector3.Lerp(closed,radial*.22f+Vector3.forward*petal.Depth,p);
                var bud=Quaternion.Euler(-4f,petal.Angle,Mathf.Sin(a)*5f);
                var open=Quaternion.Euler(0,0,petal.Angle)*Quaternion.Euler(petal.Tip,0,0);
                petal.Pivot.localRotation=Quaternion.SlerpUnclamped(bud,open,p+overshoot);
                float budLength=Mathf.Lerp(.73f,1.08f,swell);
                petal.Pivot.localScale=new Vector3(Mathf.Lerp(.27f+swell*.20f,1.08f,p),Mathf.Lerp(budLength,1.08f,p),1)*petal.Length;
            }
            for(int i=0;i<_finalePetalMaterials.Count;i++)
                _finalePetalMaterials[i].color=Color.Lerp(new Color(.61f,.50f,.37f),_finalePetalColors[i],.28f+swell*.72f);
            if(_finaleCenterMaterial)_finaleCenterMaterial.SetColor("_EmissionColor",new Color(.52f,.21f,.035f)*Mathf.SmoothStep(0,1,opening));
            if(_finalePlinthLight)_finalePlinthLight.SetColor("_EmissionColor",new Color(.70f,.30f,.055f)*(.2f+swell*.45f));
        }

        // Explicit inspection hook. Production progress still comes only from N1.
        public void PreviewFinale(float progress,float time)
            =>PreviewFinaleStage(progress,progress>=.999f?1f:0f,time,0);

        public void PreviewFinaleStage(float progress,float opening,float time,float dt)
        {
            _finaleBloom=Mathf.Clamp01(progress);_finaleOpening=Mathf.Clamp01(opening);
            ArtApplyFinalePetals(_finaleBloom,_finaleOpening,time);ArtUpdateFinaleEffects(time,dt);
        }

        void ArtSyncFinale(LevelSimulation sim,float dt)
        {
            if(!_finaleCrown)return;
            ArtAdvanceFinale(sim.FinaleProgress,_robotReactionClock,dt);
        }
        public void PreviewFinaleInput(float progress,float time,float dt)=>ArtAdvanceFinale(Mathf.Clamp01(progress),time,dt);
        void ArtAdvanceFinale(float target,float time,float dt)
        {
            _finaleBloom=Mathf.MoveTowards(_finaleBloom,target,Mathf.Max(0,dt)*.8f);
            if(target>=.999f)_finaleOpening=Mathf.MoveTowards(_finaleOpening,1f,Mathf.Max(0,dt)/2.4f);
            ArtApplyFinalePetals(_finaleBloom,_finaleOpening,time);
            if(_finaleHint)_finaleHint.Visible=target<.999f;
            ArtUpdateFinaleEffects(time,dt);
        }
        void ArtUpdateFinaleEffects(float time,float dt)
        {
            _finaleLighting=Mathf.MoveTowards(_finaleLighting,_finaleOpening>=.82f?1f:0f,Mathf.Max(0,dt)/.85f);
            float lanternGlow=Mathf.SmoothStep(0,1,_finaleLighting);
            if(_finaleLanternGlass){_finaleLanternGlass.SetColor("_BaseColor",Color.Lerp(new Color(.22f,.28f,.17f),new Color(1f,.85f,.45f),lanternGlow));_finaleLanternGlass.SetColor("_EmissionColor",new Color(1f,.72f,.2f)*lanternGlow*.8f);}
            for(int i=0;i<_finaleLamps.Count;i++)_finaleLamps[i].sharedMaterial=_finaleLighting>(i+.5f)/_finaleLamps.Count*.95f?_finaleLightOn:_finaleLightOff;
            ArtBeginMesh();
            if(_finaleOpening>.64f)
                for(int p=0;p<70;p++)
                {
                    float t=Mathf.Repeat(time*.17f+p*.618f,1f),a=p*2.399963f+time*.12f;
                    float release=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.64f,.95f,_finaleOpening));
                    float radius=(.5f+t*1.7f)*release;
                    var pos=transform.InverseTransformPoint(_finaleCrown.position)+new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius*.65f+t*.8f,-.4f-Mathf.Sin(p)*.22f);
                    float size=(.015f+.018f*Mathf.Repeat(p*.371f,1f))*Mathf.Sin(t*Mathf.PI)*release;
                    ArtQuad(pos,Vector3.right*size,Vector3.up*size);
                }
            ArtEndMesh(_pollenMesh);
        }

        void ArtClearFinale()
        {
            _finalePetals.Clear();_finaleLamps.Clear();_finaleLeaves.Clear();_finaleStem=null;_finaleCrown=null;_finaleHint=null;_pollenMesh=null;_finaleBloom=_finaleOpening=_finaleLighting=0;_finalePetalMaterials.Clear();_finalePetalColors.Clear();_finaleCenterMaterial=_finalePlinthLight=null;
            _finaleLightOff=_finaleLightOn=_finaleLanternGlass=_pollenMaterial=null;
        }
    }
}
