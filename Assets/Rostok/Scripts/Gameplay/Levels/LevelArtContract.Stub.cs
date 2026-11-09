using System;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using Rostok.Core.Levels;
using UnityEngine;

namespace Rostok.Gameplay.Levels
{
    /// <summary>
    /// Compatibility shim for the N1 level contract. Delete after art is compiled directly
    /// against that contract. Optional property getters are bound once, without frame boxing.
    /// </summary>
    public static class N3LevelContract
    {
        static readonly Func<LevelSimulation, int> Phase = Getter<int>("CurrentGustPhase");
        static readonly Func<LevelSimulation, float> Warning = Getter<float>("GustWarningProgress");
        static readonly Func<LevelSimulation, float> Direction = Getter<float>("GustDirection");
        static readonly Func<LevelSimulation, int> GustIndex = Getter<int>("ActiveGustZoneIndex");
        static readonly Func<LevelSimulation, int> HookIndex = Getter<int>("NearHookIndex");
        static readonly Func<LevelSimulation, float> Hold = Getter<float>("GateHoldProgress");
        static readonly Func<LevelSimulation, int> GateIndex = Getter<int>("ActiveGateIndex");
        static readonly Func<LevelSimulation, float> BandMin = Getter<float>("GateBandMin");
        static readonly Func<LevelSimulation, float> BandMax = Getter<float>("GateBandMax");
        static readonly Func<LevelSimulation, bool> Finale = Getter<bool>("FinaleStarted");
        static readonly Func<LevelSimulation, float> Bloom = Getter<float>("FinaleProgress");

        static Func<LevelSimulation, T> Getter<T>(string name)
        {
            var property = typeof(LevelSimulation).GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            if (property == null || property.GetGetMethod() == null) return null;
            try { return (Func<LevelSimulation, T>)Delegate.CreateDelegate(typeof(Func<LevelSimulation, T>), property.GetGetMethod()); }
            catch (ArgumentException) { return null; }
        }

        static readonly FieldInfo FinalFlower = typeof(LevelSpec).GetField("FinalFlowerIndex");
        public static int FinalFlowerIndex(LevelSpec spec) => FinalFlower != null ? (int)FinalFlower.GetValue(spec) : -1;
        public static float FinalPlantX(LevelSpec spec)
        {
            int index=FinalFlowerIndex(spec);
            return index>=0&&index<spec.Flowers.Count ? spec.Flowers[index].X : spec.FinishX+.8f;
        }
        public static float FinalPlantY(LevelSpec spec)
        {
            int index=FinalFlowerIndex(spec);
            return index>=0&&index<spec.Flowers.Count ? spec.Flowers[index].Y : spec.FinishY;
        }

        public static int NearHookIndex(LevelSimulation simulation) => HookIndex != null ? HookIndex(simulation) : simulation.NearbyAnchorIndex;
        public static int ActiveGateIndex(LevelSimulation simulation) => GateIndex != null ? GateIndex(simulation) : simulation.NearbySluiceIndex;
        public static float GateHoldProgress(LevelSimulation simulation)
        {
            if (Hold != null) return Mathf.Clamp01(Hold(simulation));
            int index = ActiveGateIndex(simulation);
            return index >= 0 && index < simulation.Spec.Sluices.Count
                ? Mathf.Clamp01(simulation.SluiceProgress[index] / Mathf.Max(.001f, simulation.Spec.Sluices[index].HoldSeconds)) : 0f;
        }
        public static float GateBandMin(LevelSimulation simulation)
        {
            if (BandMin != null) return Mathf.Clamp01(BandMin(simulation));
            int index = ActiveGateIndex(simulation);
            return index >= 0 && index < simulation.Spec.Sluices.Count ? simulation.Spec.Sluices[index].Min : 0f;
        }
        public static float GateBandMax(LevelSimulation simulation)
        {
            if (BandMax != null) return Mathf.Clamp01(BandMax(simulation));
            int index = ActiveGateIndex(simulation);
            return index >= 0 && index < simulation.Spec.Sluices.Count ? simulation.Spec.Sluices[index].Max : 1f;
        }
        public static int ActiveGustZoneIndex(LevelSimulation simulation)
        {
            if (GustIndex != null) return GustIndex(simulation);
            for (int i = 0; i < simulation.Spec.Gusts.Count; i++)
            {
                var zone = simulation.Spec.Gusts[i];
                if (simulation.Flight.X >= zone.StartX - 2f && simulation.Flight.X <= zone.EndX + 1f) return i;
            }
            return -1;
        }
        public static float GustDirection(LevelSimulation simulation)
        {
            if (Direction != null) { float value = Direction(simulation); return Mathf.Abs(value) < .001f ? 0f : Mathf.Sign(value); }
            int index = ActiveGustZoneIndex(simulation);
            return index >= 0 && index < simulation.Spec.Gusts.Count ? Mathf.Sign(simulation.Spec.Gusts[index].Strength) : 0f;
        }
        public static float GustWarningProgress(LevelSimulation simulation)
        {
            if (Warning != null) return Mathf.Clamp01(Warning(simulation));
            int index = ActiveGustZoneIndex(simulation);
            if (index < 0 || index >= simulation.Spec.Gusts.Count) return 0f;
            var zone = simulation.Spec.Gusts[index];
            if (zone.Period <= 0f || Mathf.Abs(zone.VelocityAt(simulation.Time)) > .001f) return 0f;
            float phase = Mathf.Repeat(simulation.Time, zone.Period);
            const float warningSeconds = 1.1f;
            return Mathf.Clamp01((phase - zone.Period + warningSeconds) / warningSeconds);
        }
        /// <summary>0 = None, 1 = Warning, 2 = Active.</summary>
        public static int CurrentGustPhase(LevelSimulation simulation)
        {
            if (Phase != null) return Phase(simulation);
            int index = ActiveGustZoneIndex(simulation);
            if (index < 0 || index >= simulation.Spec.Gusts.Count) return 0;
            if (GustWarningProgress(simulation) > 0f) return 1;
            // N1's zone index is only active for a warning or an active gust. For the
            // old simulation, consult its actual velocity so the visual is never active at rest.
            if (GustIndex != null && Warning != null) return 2;
            return Mathf.Abs(simulation.Spec.Gusts[index].VelocityAt(simulation.Time)) > .001f ? 2 : 0;
        }
        public static bool FinaleStarted(LevelSimulation simulation) => Finale != null ? Finale(simulation)
            : simulation.Spec.FinalCommands.Count > 0 && (simulation.Flight.X >= simulation.Spec.FinishX - 1.5f || simulation.Finished);
        public static float FinaleProgress(LevelSimulation simulation)
        {
            if (Bloom != null) return Mathf.Clamp01(Bloom(simulation));
            int count = simulation.Spec.FinalCommands.Count;
            if (count == 0 || !FinaleStarted(simulation)) return 0f;
            if (simulation.Finished || simulation.CurrentCommandIndex >= count) return 1f;
            float partial = Mathf.Clamp01(simulation.CommandProgress / Mathf.Max(.001f, simulation.CurrentCommandHoldSeconds));
            return Mathf.Clamp01((simulation.CurrentCommandIndex + partial) / count);
        }
        // Grip compatibility uses N1's real fields/events when merged. Only preview layout
        // falls back on route-relative stations while this art-only branch lacks GripSpot.
        public readonly struct N3GripSpot
        {
            public readonly float X,Y,Radius;
            public N3GripSpot(float x,float y,float radius=1.3f){X=x;Y=y;Radius=radius;}
        }
        static readonly FieldInfo GripSpotField=typeof(LevelSpec).GetField("GripSpots");
        static readonly PropertyInfo ModeProperty=typeof(LevelSimulation).GetProperty("CurrentMode");
        static readonly Func<LevelSimulation,int> NearGrip=Getter<int>("NearGripIndex"),ActiveGrip=Getter<int>("ActiveGripIndex");
        static readonly Func<LevelSimulation,float> GripStrength=Getter<float>("GripForce"),GripAmount=Getter<float>("GripProgress"),GripEntry=Getter<float>("GripEntryProgress"),GripMin=Getter<float>("GripBandMin"),GripMax=Getter<float>("GripBandMax");
        static readonly Func<LevelSimulation,bool[]> TakenGrip=Getter<bool[]>("GripTaken");
        static readonly Func<LevelSimulation,int,bool> AvailableGrip=CapsuleAvailabilityGetter();
        static readonly Dictionary<LevelSpec,IReadOnlyList<N3GripSpot>> GripLayouts=new Dictionary<LevelSpec,IReadOnlyList<N3GripSpot>>();
        static Func<LevelSimulation,int,bool> CapsuleAvailabilityGetter()
        {
            var method=typeof(LevelSimulation).GetMethod("IsCapsuleAvailable",new[]{typeof(int)});
            if(method==null)return null;
            try{return (Func<LevelSimulation,int,bool>)Delegate.CreateDelegate(typeof(Func<LevelSimulation,int,bool>),method);}catch(ArgumentException){return null;}
        }
        public static IReadOnlyList<N3GripSpot> GripSpots(LevelSpec spec)
        {
            if(GripLayouts.TryGetValue(spec,out var cached))return cached;
            var spots=new List<N3GripSpot>();
            if(GripSpotField!=null&&GripSpotField.GetValue(spec) is IEnumerable source)
                foreach(var item in source)
                {
                    if(item==null)continue;var type=item.GetType();
                    var x=type.GetField("X");var y=type.GetField("Y");var radius=type.GetField("Radius");
                    if(x!=null&&y!=null)spots.Add(new N3GripSpot((float)x.GetValue(item),(float)y.GetValue(item),radius!=null?(float)radius.GetValue(item):1.3f));
                }
            else if(spec.Route!=null)
            {
                int count=spec.Id=="seed-hall"?5:1;
                for(int i=0;i<count;i++)
                {
                    float x=spec.Route.Length*(count==1?.08f:Mathf.Lerp(.1f,.78f,i/(float)(count-1)));
                    spots.Add(new N3GripSpot(x,spec.Route.CenterAt(x)-.8f));
                }
            }
            GripLayouts[spec]=spots;return spots;
        }
        public static bool HasGripContract=>GripSpotField!=null&&ModeProperty!=null;
        public static int CurrentMode(LevelSimulation sim)=>ModeProperty!=null?Convert.ToInt32(ModeProperty.GetValue(sim)):sim.Mode==LevelMode.Watering?2:0;
        public static int NearGripIndex(LevelSimulation sim)
        {
            if(NearGrip!=null)return NearGrip(sim);
            var spots=GripSpots(sim.Spec);
            for(int i=0;i<spots.Count;i++)if(Vector2.Distance(new Vector2(sim.Flight.X,sim.Flight.Y),new Vector2(spots[i].X,spots[i].Y+.8f))<=spots[i].Radius)return i;
            return -1;
        }
        public static int ActiveGripIndex(LevelSimulation sim)=>ActiveGrip!=null?ActiveGrip(sim):-1;
        public static float GripForce(LevelSimulation sim)=>GripStrength!=null?Mathf.Clamp01(GripStrength(sim)):0;
        public static float GripProgress(LevelSimulation sim)=>GripAmount!=null?Mathf.Clamp01(GripAmount(sim)):0;
        public static float GripEntryProgress(LevelSimulation sim)=>GripEntry!=null?Mathf.Clamp01(GripEntry(sim)):0;
        public static float GripBandMin(LevelSimulation sim)=>GripMin!=null?Mathf.Clamp01(GripMin(sim)):.4f;
        public static float GripBandMax(LevelSimulation sim)=>GripMax!=null?Mathf.Clamp01(GripMax(sim)):.65f;
        public static bool[] GripTaken(LevelSimulation sim)=>TakenGrip!=null?TakenGrip(sim):null;
        public static bool IsCapsuleAvailable(LevelSimulation sim,int index)=>AvailableGrip!=null?AvailableGrip(sim,index):true;
        public static IDisposable ObserveGrip(LevelSimulation sim,Action<int> seedGripped,Action<int> capsuleCracked,Action<int> capsuleRegrown)
            =>new GripObserver(sim,seedGripped,capsuleCracked,capsuleRegrown);
        sealed class GripObserver:IDisposable
        {
            readonly LevelSimulation _sim;readonly EventInfo[] _events=new EventInfo[3];readonly Action<int>[] _callbacks;
            public GripObserver(LevelSimulation sim,Action<int> success,Action<int> crack,Action<int> regrow)
            {
                _sim=sim;_callbacks=new[]{success,crack,regrow};string[] names={"SeedGripped","CapsuleCracked","CapsuleRegrown"};
                for(int i=0;i<3;i++){_events[i]=typeof(LevelSimulation).GetEvent(names[i]);if(_events[i]!=null&&_callbacks[i]!=null)_events[i].AddEventHandler(sim,_callbacks[i]);}
            }
            public void Dispose(){for(int i=0;i<3;i++)if(_events[i]!=null&&_callbacks[i]!=null)_events[i].RemoveEventHandler(_sim,_callbacks[i]);}
        }

    }
}
