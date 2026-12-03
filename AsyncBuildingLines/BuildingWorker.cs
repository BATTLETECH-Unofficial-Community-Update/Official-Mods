using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using BattleTech;
using HarmonyLib;
using UnityEngine;

namespace AsyncBuildingLines
{
    internal static class BuildingWorker
    {
        internal sealed class Ticket
        {
            internal long Generation;
            internal string Target;
            internal Vector3 SourcePosition, TargetPosition;
            internal Vector3[] Sources, Targets;
            internal float Range, RangeSquared;
            internal Vector3 Hit, CollisionFrom, CollisionTo;
            internal bool HasCollisionRay, AmbiguousCollision;
            internal LineOfFireLevel Result;
            internal volatile bool Ready;
        }

        // Only tickets, immutable maps, and this queue cross to the worker.
        sealed class Runner
        {
            readonly object gate=new object();
            sealed class Work
            {
                internal BuildingMap Map;
                internal List<Ticket> Tickets;
            }
            Work queued;
            internal volatile string Failure;
            internal long Completed, BatchTicks;
            volatile bool stopped;
            volatile int revision;
            internal readonly Thread Thread;
            internal Runner()
            {
                Thread = new Thread(Run) { Name="Building firing lines", IsBackground=true };
                Thread.Start();
            }
            internal void Submit(BuildingMap terrain,List<Ticket> tickets)
            {
                lock(gate) { revision++; queued=new Work { Map=terrain,Tickets=tickets }; Monitor.Pulse(gate); }
            }
            internal void Discard()
            {
                lock(gate) { revision++; queued=null; }
            }
            internal void Stop()
            {
                lock(gate) { stopped=true; queued=null; Monitor.Pulse(gate); }
            }
            void Run()
            {
                var points=new List<Point>(512);
                while(true)
                {
                    Work work;
                    int workRevision;
                    lock(gate)
                    {
                        while(!stopped && queued==null) Monitor.Wait(gate);
                        if(stopped) return;
                        work=queued; queued=null; workRevision=revision;
                    }
                    long started=Stopwatch.GetTimestamp();
                    int completed=0;
                    foreach(var t in work.Tickets)
                    {
                        if(stopped) return;
                        if(workRevision!=revision) break;
                        try { Compute(work.Map,t,points); completed++; }
                        catch(Exception ex) { Failure=ex.ToString(); return; }
                    }
                    Interlocked.Add(ref Completed,completed);
                    Interlocked.Add(ref BatchTicks,Stopwatch.GetTimestamp()-started);
                }
            }
            static void Compute(BuildingMap terrain,Ticket t,List<Point> points)
            {
                var hit=t.TargetPosition;
                float closest=999999.9f;
                var result=LineOfFireLevel.LOFBlocked;
                foreach(var from in t.Sources)
                foreach(var to in t.Targets)
                {
                    if(!((from-to).sqrMagnitude<=t.RangeSquared)) continue;
                    if(terrain.Clear(from,to,t.Target,t.Range,points,out var obstacle))
                    {
                        result=LineOfFireLevel.LOFClear;
                        goto publish;
                    }
                    float distance=Vector3.Distance(obstacle,t.SourcePosition);
                    if(distance<closest)
                    {
                        t.AmbiguousCollision=t.HasCollisionRay && closest-distance<=0.002f && !hit.Equals(obstacle);
                        closest=distance; hit=obstacle;
                        t.HasCollisionRay=true; t.CollisionFrom=from; t.CollisionTo=to;
                    }
                    else if(t.HasCollisionRay && distance-closest<=0.002f && !hit.Equals(obstacle))
                    {
                        t.AmbiguousCollision=true;
                    }
                }
                publish:
                t.Hit=hit;
                t.Result=result;
                t.Ready=true;
            }
        }

        static Runner runner;
        static BuildingMap map;
        static long generation;
        static CombatGameState combat;
        static List<Ticket> batch;
        static readonly Dictionary<AbstractActor,float> ranges=new Dictionary<AbstractActor,float>();
        static readonly Dictionary<ICombatant,Vector3[]> targets=new Dictionary<ICombatant,Vector3[]>();
        static string logFile;
        internal static bool Enabled;
        internal static int Submitted, Served, Late, Stale, Invalidations, Projected, Ambiguous;
        internal static void Log(string text)
        {
            try { File.AppendAllText(logFile,text+Environment.NewLine); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
        }
        internal static string Totals
        {
            get
            {
                long completed=runner==null ? 0 : Interlocked.Read(ref runner.Completed);
                long elapsed=runner==null ? 0 : Interlocked.Read(ref runner.BatchTicks);
                return $"submitted={Submitted} served={Served} late={Late} stale={Stale} invalidations={Invalidations} projected={Projected} ambiguous={Ambiguous} completed_tickets={completed} worker_batch_elapsed_ms={elapsed*1000d/Stopwatch.Frequency:F3}";
            }
        }

        internal static bool Install(Harmony h,string path)
        {
            logFile=Path.Combine(path,"worker.txt");
            var method=AccessTools.Method(typeof(LineOfSight),"GetLineOfFireUncached");
            var prefixes=Harmony.GetPatchInfo(method)?.Prefixes.ToArray() ?? Array.Empty<Patch>();
            foreach(var p in prefixes) Log("prefix "+p.PatchMethod.DeclaringType.FullName+"."+p.PatchMethod.Name);
            var replacements=prefixes.Where(p => RayCompatibility.IsStrategicPrefix(p)).ToArray();
            var strategicAssembly=AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>a.GetName().Name=="StrategicOperations");
            strategic=null;
            if(strategicAssembly!=null)
            {
                if(replacements.Length!=1) { Log("Unknown StrategicOperations firing-line implementation"); return false; }
                strategic=new StrategicState(strategicAssembly);
            }
            patchOwner=h.Id;
            if (!RayCompatibility.Check(patchOwner, strategic != null)) return false;
            Log(strategic==null ? "algorithm=vanilla" : "algorithm=StrategicOperations");
            var first=new HarmonyMethod(typeof(BuildingWorker),nameof(Use)) {
                before=replacements.Select(p=>p.owner).Distinct().ToArray(),
                after=prefixes.Except(replacements).Select(p=>p.owner).Distinct().ToArray()
            };
            h.Patch(method,prefix:first);
            h.Patch(AccessTools.Method(typeof(MapTerrainDataCell),"UpdateCachedValues"),prefix:new HarmonyMethod(typeof(BuildingWorker),nameof(Invalidate)));
            h.Patch(AccessTools.Method(typeof(BattleTech.Building),"HandleDeath"),prefix:new HarmonyMethod(typeof(BuildingWorker),nameof(Invalidate)));
            h.Patch(AccessTools.Method(typeof(CombatGameState),"OnCombatGameDestroyed"),
                finalizer:new HarmonyMethod(typeof(BuildingWorker),nameof(OnCombatDestroyed)));
            return true;
        }

        internal static bool Owns(CombatGameState current) => ReferenceEquals(combat,current);

        internal static void BindCombat(CombatGameState current)
        {
            if (Owns(current)) return;
            if (combat!=null) Stop();
            combat=current;
        }

        static void OnCombatDestroyed(CombatGameState __instance)
        {
            if (Owns(__instance)) Stop();
        }

        internal static bool Begin(CombatGameState current)
        {
            if(!Enabled || UnityGameInstance.BattleTechGame.IsMultiplayer) return false;
            BindCombat(current);
            if(!RayCompatibility.Check(patchOwner, strategic != null)) return false;
            var visibility=current.Constants.Visibility;
            if(!(visibility.RatioFullVis>0 && visibility.RatioFullVis<=1 && visibility.RatioObstructedVis>0)) return false;
            if(runner?.Failure!=null) return false;
            batch=new List<Ticket>();
            ranges.Clear(); targets.Clear();
            return true;
        }
        static float Range(AbstractActor shooter)
        {
            var w=shooter.GetLongestRangeWeapon(false);
            return Mathf.Max(w==null ? 0f : w.MaxRange,combat.LOS.GetAdjustedSpotterRange(shooter,null));
        }
        static Vector3[] Sources(AbstractActor a,Vector3 from,Vector3 to)
        {
            var direction=to-from;
            direction.y=0f;
            return a.GetLOSSourcePositions(from,Quaternion.LookRotation(direction));
        }
        static StrategicState strategic;
        static string patchOwner;
        internal static void AddGarrisons(HashSet<string> buildings) => strategic?.AddGarrisons(buildings);
        internal static bool Ordinary(AbstractActor a) => !(a is Turret) && (strategic==null || !strategic.IsAttached(a.GUID));
        internal static Ticket Capture(AbstractActor a,ICombatant b)
        {
            if(batch==null) return null;
            if(map==null) { map=new BuildingMap(combat); generation++; }
            if(runner==null) runner=new Runner();
            if(!ranges.TryGetValue(a,out float range)) ranges[a]=range=Range(a);
            if(!targets.TryGetValue(b,out var ends))
                targets[b]=ends=(Vector3[])b.GetLOSTargetPositions(b.CurrentPosition,b.CurrentRotation).Clone();
            var t=new Ticket{Generation=generation,Target=b.GUID,SourcePosition=a.CurrentPosition,TargetPosition=b.CurrentPosition,
                Range=range,RangeSquared=Mathf.Pow(range,2f),Targets=ends,
                Sources=(Vector3[])Sources(a,a.CurrentPosition,b.CurrentPosition).Clone()};
            batch.Add(t);
            return t;
        }
        internal static void Submit()
        {
            if(batch==null) return;
            Submitted+=batch.Count;
            if(map!=null && batch.Count>0) runner.Submit(map,batch);
            batch=null;
            targets.Clear(); ranges.Clear();
        }
        internal static BuildingMap CurrentMap => map;

        static bool Equal(Vector3[] a,Vector3[] b)
        {
            if(a.Length!=b.Length) return false;
            for(int i=0;i<a.Length;i++) if(!a[i].Equals(b[i])) return false;
            return true;
        }
        static bool Use(bool __runOriginal,LineOfSight __instance,AbstractActor source,Vector3 sourcePosition,ICombatant target,Vector3 targetPosition,
                        Quaternion targetRotation,ref Vector3 collisionWorldPos,ref LineOfFireLevel __result)
        {
            if(!__runOriginal || Feature.Bypass) return true;
            var t=Feature.GetPrepared(source,target);
            if(t==null || RayCompatibility.SpecialRayActive()) return true;
            if(!t.Ready) { Late++; return true; }
            if(map==null || t.Generation!=generation || target.IsDead || target.IsTabTarget || !Ordinary(source) || !t.SourcePosition.Equals(sourcePosition) || !t.TargetPosition.Equals(targetPosition)
                || !Range(source).Equals(t.Range) || !Equal(t.Sources,Sources(source,sourcePosition,targetPosition))
                || !Equal(t.Targets,target.GetLOSTargetPositions(targetPosition,targetRotation)))
            { Stale++; return true; }
            var hit=t.Hit;
            if(t.AmbiguousCollision) { Ambiguous++; return true; }
            if(t.HasCollisionRay)
            {
                // Let the shipped method project the one winning collision ray. Its final Y can
                // differ by a float ULP from the same arithmetic compiled in a mod assembly.
                if(__instance.HasLineOfFire(t.CollisionFrom,t.CollisionTo,t.Target,t.Range,out hit)) { Stale++; return true; }
                Projected++;
            }
            Served++;
            collisionWorldPos=hit;
            __result=t.Result;
            return false;
        }
        internal static void EndBatch()
        {
            runner?.Discard();
            batch=null;
            targets.Clear(); ranges.Clear();
        }
        static void Invalidate()
        {
            if(map==null) return;
            map=null;
            EndBatch();
            Invalidations++;
        }
        static void Stop()
        {
            if(!Enabled) return;
            runner?.Stop();
            try
            {
                Log(Totals);
                if(runner?.Failure!=null) Log(runner.Failure);
            }
            finally
            {
                runner=null; map=null; batch=null; combat=null;
                Submitted=Served=Late=Stale=Invalidations=Projected=Ambiguous=0;
                Feature.Reset();
            }
        }
    }
}
