using System.Collections.Generic;
using Rostok.Core.Levels;
using Rostok.UI.Hints;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rostok.Gameplay.Levels
{
    public sealed partial class LevelWorldView
    {
        sealed class FlowerArt
        {
            public Transform Crown, Bud;
            public int Index;
            public WorldHintIcon Hint;
            public float Bloom;
        }
        sealed class FinalePetal
        {
            public Transform Pivot;
            public float Angle, Delay, Length, Depth, Tip;
        }
        readonly List<FinalePetal> _finalePetals=new List<FinalePetal>();
        readonly List<Renderer> _finaleLamps=new List<Renderer>();
        Transform _finaleCrown;
        WorldHintIcon _finaleHint;
        Mesh _pollenMesh;
        Material _finaleLightOff,_finaleLightOn,_finaleLanternGlass,_pollenMaterial;
        float _finaleBloom;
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
            root.SetParent(_mechanics,false);root.localPosition=new Vector3(x,0,.15f);
            float potY=Mathf.Max(.16f,y-1.35f);
            ArtAuthoredPlantPlinth(root,potY,.78f);
            var pot=Model("22-planter-round",true,root,new Vector3(0,potY,0),1f);
            if(pot)ArtFitModel(pot,.4f,.82f);
            var crown=new GameObject("Живое растение: бутон и раскрытые цветы").transform;crown.SetParent(root,false);crown.localPosition=new Vector3(0,potY+.31f,0);
            string[] names={"03-daisy-white","11-shrub-flowering","24-lavender-cluster"};
            var plant=Model(names[index%names.Length],true,crown,Vector3.zero,1f);
            if(plant){ArtFitModel(plant,1.08f,index%3==1?1.12f:0);CombinePlantCrown(plant.transform);}
            var bud=new GameObject("Закрытый бутон").transform;bud.SetParent(root,false);bud.localPosition=new Vector3(0,y-.13f,-.17f);
            var budMaterial=index%3==2?_modelPalette[13]:_modelPalette[12];
            var mesh=ArtPetalMesh("Лепесток бутона",.23f,.11f);
            for(int p=0;p<5;p++)
            {
                var part=new GameObject("Сложенный лепесток");part.transform.SetParent(bud,false);part.transform.localRotation=Quaternion.Euler(0,0,p*72);
                part.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=part.AddComponent<MeshRenderer>();renderer.sharedMaterial=budMaterial;renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            var hint=root.gameObject.AddComponent<WorldHintIcon>();hint.Target=bud;hint.Icon=HintIcons.Water;hint.Offset=new Vector3(.72f,.38f,-.35f);hint.Size=56;
            _flowers.Add(root);_flowerArt.Add(new FlowerArt{Crown=crown,Bud=bud,Index=index,Hint=hint});
            crown.localScale=new Vector3(.55f,.78f,.55f);
            RegisterArtSupport(root,false,"Поливаемое растение: горшок на пьедестале");
        }

        public void PreviewFlower(int index,float progress)
        {
            foreach(var flower in _flowerArt)
            {
                if(flower.Index!=index)continue;
                float p=Mathf.Clamp01(progress);flower.Bloom=p;
                flower.Crown.localScale=new Vector3(Mathf.Lerp(.48f,1.08f,p),Mathf.Lerp(.75f,1.04f,p),Mathf.Lerp(.48f,1.08f,p));
                flower.Bud.localScale=Vector3.one*Mathf.Lerp(1f,.08f,Mathf.SmoothStep(.35f,.9f,p));
            }
        }

        void ArtSyncFlowers(LevelSimulation sim,float dt)
        {
            foreach(var art in _flowerArt)
            {
                bool watered=art.Index<sim.FlowerWatered.Length&&sim.FlowerWatered[art.Index];
                if(art.Hint)art.Hint.Visible=!watered;
                float progress=art.Index<sim.FlowerProgress.Length?Mathf.Clamp01(sim.FlowerProgress[art.Index]/Mathf.Max(.1f,_spec.Flowers[art.Index].HoldSeconds)):0;
                float target=watered?1f:_spec.Flowers[art.Index].IsOpen(sim.Time)?.58f:.08f;
                art.Bloom=Mathf.Lerp(art.Bloom,Mathf.Max(target,progress),1f-Mathf.Exp(-dt*3f));
                float b=art.Bloom;
                art.Crown.localScale=new Vector3(Mathf.Lerp(.48f,1.08f,b),Mathf.Lerp(.75f,1.04f,b),Mathf.Lerp(.48f,1.08f,b));
                art.Bud.localScale=Vector3.one*Mathf.Lerp(1f,.08f,Mathf.SmoothStep(.35f,.9f,b));
            }
        }

        void ArtMakeFinalPlant(float x,float y)
        {
            var root=new GameObject("Сердце оранжереи: большое растение на постаменте").transform;
            root.SetParent(_mechanics,false);root.localPosition=new Vector3(x+.15f,0,.65f);
            // Its roots, pot and the actual floor remain one connected assembly.
            ArtAuthoredPlantPlinth(root,1.01f,2.6f);
            var pot=Model("22-planter-round",true,root,new Vector3(0,1.01f,0),1f);if(pot)ArtFitModel(pot,.68f,1.9f);
            var foliage=Model("11-shrub-flowering",true,root,new Vector3(0,1.4f,.8f),1f);if(foliage){ArtFitModel(foliage,2.15f,2.35f);CombinePlantCrown(foliage.transform);}
            foreach(float side in new[]{-1f,1f})
            {
                var fern=Model("12-fern-rosette",true,root,new Vector3(side*.9f,1.38f,-.05f),1f);if(fern)ArtFitModel(fern,1.05f,1.25f);
                ArtTube("Корень из чаши в стебель",root,new List<Vector3>{new Vector3(side*.72f,1.51f,.05f),new Vector3(side*.24f,2.1f,.12f),new Vector3(0,3.4f,-.1f)},.09f,_sage);
            }
            ArtTube("Главный живой стебель",root,new List<Vector3>{new Vector3(0,1.45f,.1f),new Vector3(-.14f,2.35f,.05f),new Vector3(.12f,3.15f,0),new Vector3(0,3.8f,-.28f)},.095f,_sage);
            // The crown is in world-local coordinates, so the water jet can target its centre.
            _finaleCrown=new GameObject("Сердце: раскрывающаяся корона").transform;_finaleCrown.SetParent(root,false);
            _finaleCrown.localPosition=new Vector3(0,3.8f,-.28f);
            _finaleHint=root.gameObject.AddComponent<WorldHintIcon>();_finaleHint.Target=_finaleCrown;_finaleHint.Icon=HintIcons.Water;_finaleHint.Offset=new Vector3(1.65f,.45f,-.3f);
            var petalOuter=Mat("Сердце: сливочно-розовые лепестки",new Color(1f,.73f,.59f),0,.52f);
            var petalInner=Mat("Сердце: золотистые внутренние лепестки",new Color(1f,.88f,.57f),0,.5f);
            var petalMesh=ArtPetalMesh("Сердце: изогнутый лепесток",1.12f,.39f);
            for(int ring=0;ring<2;ring++)
            {
                int count=ring==0?11:8;
                for(int p=0;p<count;p++)
                {
                    float a=p*360f/count+ring*18f+Mathf.Sin(p*2.37f)*3.5f;
                    var pivot=new GameObject("Лепесток сердца "+ring+"."+p).transform;pivot.SetParent(_finaleCrown,false);
                    var face=new GameObject("Живой лепесток");face.transform.SetParent(pivot,false);face.transform.localScale=Vector3.one*(ring==0?1f:.7f);
                    face.AddComponent<MeshFilter>().sharedMesh=petalMesh;var renderer=face.AddComponent<MeshRenderer>();renderer.sharedMaterial=ring==0?petalOuter:petalInner;renderer.shadowCastingMode=ShadowCastingMode.Off;
                    _finalePetals.Add(new FinalePetal{Pivot=pivot,Angle=a,Delay=ring==0?.06f:0,Length=.95f+Mathf.Sin(p*2.19f+ring)*.07f,Depth=ring==0?.055f:-.07f,Tip=Mathf.Sin(p*1.7f+ring)*5f});
                }
            }
            var calyx=Model("13-hosta-rosette",true,_finaleCrown,new Vector3(0,-.4f,.17f),1f);
            if(calyx){ArtFitModel(calyx,.42f,1.05f);CombinePlantCrown(calyx.transform);}
            var stamens=new GameObject("Тычинки и пыльники сердца").transform;stamens.SetParent(_finaleCrown,false);
            Sphere("Золотая сердцевина",new Vector3(0,0,-.14f),new Vector3(.35f,.35f,.17f),_modelPalette[5],stamens);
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
                float half=2.5f,top=6.6f;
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
                var lanternRoot=new GameObject("Финальный фонарь на цепи "+side).transform;lanternRoot.SetParent(_mechanics,false);lanternRoot.localPosition=new Vector3(x+side*2.45f,0,1.45f);
                const float baseY=4.18f,lampHeight=.92f,barY=6.02f;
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
            ArtApplyFinalePetals(0,0);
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
                    vertices.Add(new Vector3(u*w,t*length,-.22f*Mathf.Sin(t*Mathf.PI)+u*u*.11f));uv.Add(new Vector2((u+1)*.5f,t));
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

        void ArtApplyFinalePetals(float progress,float time)
        {
            foreach(var petal in _finalePetals)
            {
                float p=Mathf.SmoothStep(0,1,Mathf.Clamp01((progress-petal.Delay)/(.92f-petal.Delay)));
                float a=petal.Angle*Mathf.Deg2Rad;
                petal.Pivot.localPosition=new Vector3(-Mathf.Sin(a),Mathf.Cos(a),0)*Mathf.Lerp(.02f,.17f,p)+Vector3.forward*petal.Depth;
                petal.Pivot.localRotation=Quaternion.Euler(0,0,petal.Angle)*Quaternion.Euler(Mathf.Lerp(82f,petal.Tip,p)+Mathf.Sin(time*1.4f+a)*p*1.7f,0,0);
                petal.Pivot.localScale=Vector3.one*(Mathf.Lerp(.62f,1f,p)*petal.Length);
            }
        }

        // Explicit inspection hook. Production progress still comes only from N1.
        public void PreviewFinale(float progress,float time)
        {
            _finaleBloom=Mathf.Clamp01(progress);ArtApplyFinalePetals(_finaleBloom,time);
        }

        void ArtSyncFinale(LevelSimulation sim,float dt)
        {
            if(!_finaleCrown)return;
            float target=N3LevelContract.FinaleProgress(sim);_finaleBloom=Mathf.MoveTowards(_finaleBloom,target,dt*.3f);
            ArtApplyFinalePetals(_finaleBloom,sim.Time);
            if(_finaleHint)_finaleHint.Visible=target<.999f;
            float lanternGlow=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.68f,.91f,_finaleBloom));
            if(_finaleLanternGlass){_finaleLanternGlass.SetColor("_BaseColor",Color.Lerp(new Color(.22f,.28f,.17f),new Color(1f,.85f,.45f),lanternGlow));_finaleLanternGlass.SetColor("_EmissionColor",new Color(1f,.72f,.2f)*lanternGlow*.8f);}
            for(int i=0;i<_finaleLamps.Count;i++)_finaleLamps[i].sharedMaterial=_finaleBloom>(i+.5f)/_finaleLamps.Count*.85f?_finaleLightOn:_finaleLightOff;
            ArtBeginMesh();
            if(_finaleBloom>.05f)
                for(int p=0;p<70;p++)
                {
                    float t=Mathf.Repeat(sim.Time*.17f+p*.618f,1f),a=p*2.399963f+sim.Time*.12f;
                    float radius=(.5f+t*1.7f)*_finaleBloom;
                    var pos=transform.InverseTransformPoint(_finaleCrown.position)+new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius*.65f+t*.8f,-.4f-Mathf.Sin(p)*.22f);
                    float size=(.015f+.018f*Mathf.Repeat(p*.371f,1f))*Mathf.Sin(t*Mathf.PI);
                    ArtQuad(pos,Vector3.right*size,Vector3.up*size);
                }
            ArtEndMesh(_pollenMesh);
        }

        void ArtClearFinale()
        {
            _finalePetals.Clear();_finaleLamps.Clear();_finaleCrown=null;_finaleHint=null;_pollenMesh=null;_finaleBloom=0;
            _finaleLightOff=_finaleLightOn=_finaleLanternGlass=_pollenMaterial=null;
        }
    }
}
