using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Rpg;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.XR;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class ObstacleProbe
{
    const string Root = "D:/UnityProjects/NarutoVR-PICO/Library/EnemyObstacle1128";
    const string Fixture = "D:/UnityProjects/NarutoVR-PICO/Library/EnemyObstacle1128/postrepair.json";
    const string Session = "Ch02.EnemyGroundActors1128";
    const string SavePrefix = "ch02-enemy-contact-test-";
    static readonly string[] Kinds = { "stone-carrier", "canjiou", "zhihuocanji" };
    static string Output => Path.Combine(Root, "actors-" + (Environment.GetEnvironmentVariable("CH02_GROUND_VARIANT") ?? "debug") + ".txt");
    static ObstacleProbe() => EditorApplication.update += OnPlay;
    static T Get<T>() where T : Component => Object.FindObjectsByType<T>(FindObjectsSortMode.None).Single();
    static void Log(string message) { File.AppendAllText(Output, message + Environment.NewLine); Debug.Log("CH02_ENEMY_CONTACT " + message); }
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    public static void Run()
    {
        var expected = Environment.GetEnvironmentVariable("CH02_CONTACT_PROJECT") ?? "D:/UnityProjects/NarutoVR-PICO/Library/EnemyObstacle1128/Project";
        var actual = Path.GetFullPath(Path.Combine(Application.dataPath, "..")).Replace('\\', '/');
        Require(Application.isBatchMode && 
                actual.Equals(Path.GetFullPath(expected).Replace('\\', '/'), StringComparison.OrdinalIgnoreCase), "Run only in the isolated desktop QA project");
        EditorSceneManager.OpenScene("Assets/Scene/Chapter02_SuspendedPath.unity");
        var player = Get<LinearRpgController>();
        player.autoLoad = true;
        player.saveFileName = SavePrefix + Guid.NewGuid().ToString("N") + ".json";
        var save = Path.Combine(Root, player.saveFileName);
        File.Copy(Fixture, save);
        File.WriteAllText(Output, "");
        SessionState.SetString(Session, save);
        EditorApplication.EnterPlaymode();
    }

    static async void OnPlay()
    {
        var save = SessionState.GetString(Session, "");
        if (!Application.isPlaying || save.Length == 0) return;
        SessionState.EraseString(Session);
        int code = 1;
        try { await MeasureActors(); code = 0; }
        catch (Exception ex) { Log("FAIL " + ex); }
        finally
        {
            if (Path.GetFileName(save).StartsWith(SavePrefix, StringComparison.Ordinal) && File.Exists(save)) File.Delete(save);
            EditorApplication.Exit(code);
        }
    }

    static async Task Until(Func<bool> test, string reason)
    {
        double deadline = EditorApplication.timeSinceStartup + 16;
        while (!test() && EditorApplication.timeSinceStartup < deadline) await Awaitable.NextFrameAsync();
        Require(test(), reason);
    }

    static bool TryFloor(Vector3 pos, out RaycastHit ground, int mask = ~0)
    {
        var hits = Physics.RaycastAll(pos + Vector3.up * .42f, Vector3.down, 1.5f, mask, QueryTriggerInteraction.Ignore)
            .Where(hit => !hit.collider.GetComponentInParent<EnemyController>() && !hit.collider.GetComponentInParent<BallastStone>())
            .OrderBy(hit => hit.distance).ToArray();
        ground = hits.FirstOrDefault();
        return hits.Length > 0;
    }

    static void MeasureResiduals(RpgLocomotionController loc)
    {
        var surface = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None)
            .Single(item => item.gameObject.name.Contains("工奴地面导航"));
        var mesh = NavMesh.CalculateTriangulation();
        int measured = 0;
        for (int i = 0; i < mesh.indices.Length; i += 3)
        {
            Vector3[] corners = { mesh.vertices[mesh.indices[i]], mesh.vertices[mesh.indices[i + 1]], mesh.vertices[mesh.indices[i + 2]] };
            Vector3 center = (corners[0] + corners[1] + corners[2]) / 3;
            if (center.y < 79.4f || center.y > 80.5f || !TryFloor(center, out var hit, loc.floorLayers)) continue;
            measured++;
            if (Mathf.Abs(center.y - hit.point.y) > .11f)
                Log($"surface={surface.name} triangle={i / 3} nav={center:F4} floor={hit.point:F4} collider={hit.collider.name} corners={string.Join(";", corners.Select(v => v.ToString("F4")))}");
        }
        Log($"measured altar-level surface centers={measured}");
    }

    static async Task MeasureActors()
    {
        var xr = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(xr);
        Require(!xr.Any(item => item.running), "XR display active");
        Log("Play with zero running XR displays");
        var player = Get<LinearRpgController>();
        var loc = player.locomotion;
        var manager = Get<EnemyManager>();
        var room = Object.FindObjectsByType<CombatRoomEncounter>(FindObjectsSortMode.None)
            .Single(item => item.spawnPoints.Any(spawn => spawn.enemyId == "stone-carrier"));
        await Until(() => player.CanAct && player.StageAt(player.StageIndex).stageId == "CH02_REACH_HUB", "the isolated fixture did not load");
        Vector3 feet = new(-9.1214f, 80f, 42f);
        loc.rigRoot.position += feet - loc.PlayerFloorPosition;
        Physics.SyncTransforms();
        int simulations = 0;
        await Until(() => Kinds.All(kind => manager.ActiveEnemies.Values.Count(active => active.EnemyId == kind && !active.Defeated) == 1), "three production altar leases failed to spawn");
        var agents = Kinds.ToDictionary(kind => kind, kind => manager.ActiveEnemies.Values.Single(e => e.EnemyId == kind).Controller);
        var melee = agents["canjiou"];
        var carrier = agents["stone-carrier"];
        var ranged = agents["zhihuocanji"];
        // Search the actual altar's baked mesh and static colliders for a comparable thin sight-blocking prop.
        var staticRoute=new NavMeshPath();
        var matched=new HashSet<string>();
        int tested=0, occluded=0;
        for (float x=-19; x<=1; x+=.5f)
        for (float z=21; z<=43; z+=.5f)
        foreach(var dir in new[]{Vector3.right,Vector3.forward}){
            var start=new Vector3(x,80,z);
            var end=start+dir*1.4f;
            if(!NavMesh.SamplePosition(start,out var a,.14f,NavMesh.AllAreas) ||
               !NavMesh.SamplePosition(end,out var b,.14f,NavMesh.AllAreas)) continue;
            tested++;
            var from=a.position+Vector3.up*1.4f;
            var to=b.position+Vector3.up*1.2f;
            foreach(var h in Physics.RaycastAll(from,(to-from).normalized,Vector3.Distance(from,to),melee.obstructionMask,QueryTriggerInteraction.Ignore)){
                if(h.collider.attachedRigidbody || h.collider.GetComponentInParent<EnemyController>())continue;
                if(!NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,staticRoute) ||
                    staticRoute.status!=NavMeshPathStatus.PathComplete || staticRoute.corners.Length<3)continue;
                occluded++;
                if(matched.Add(h.collider.name))Log($"existing fixture candidate={h.collider.name} from={a.position:F2} to={b.position:F2} corners={staticRoute.corners.Length}");
            }
        }
        Log($"actual platform surveyed clear-nav pairs={tested} occluded reachable detours={occluded} collider names={string.Join(",",matched)}");
        var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cover.name = "QA thin waist-to-head screen";
        cover.transform.position = new Vector3(-9.1214f, 81.25f, 37.3f);
        cover.transform.localScale = new Vector3(1.4f, 2.5f, .15f);
        var carve = cover.AddComponent<NavMeshObstacle>();
        carve.shape = NavMeshObstacleShape.Box;
        carve.size = Vector3.one;
        carve.carving = true;
        carve.carvingTimeToStationary = 0;
        var carrierStart = carrier.transform.position;
        var carrierCover = GameObject.CreatePrimitive(PrimitiveType.Cube);
        carrierCover.name = "QA stone route cover";
        carrierCover.transform.position = new Vector3(carrierStart.x,81.15f,carrierStart.z-2f);
        carrierCover.transform.localScale = new Vector3(.8f,2.3f,.4f);
        var stoneCarve = carrierCover.AddComponent<NavMeshObstacle>();
        stoneCarve.shape=NavMeshObstacleShape.Box; stoneCarve.size=Vector3.one;
        stoneCarve.carving=true; stoneCarve.carvingTimeToStationary=0;
        Physics.SyncTransforms();
        for(int i=0; i<16; i++) await Awaitable.NextFrameAsync();
        Vector3 playerSite = new(-9.1214f, 80f, 38f);
        Vector3 actorSite = new(-9.1214f, 80f, 36.60f);
        loc.rigRoot.position += playerSite - loc.PlayerFloorPosition;
        Physics.SyncTransforms();
        await Until(()=>room.HasStarted && room.PlayerInside,"altar did not engage");
        Require(melee.Agent.Warp(actorSite),"warp failed");
        Physics.SyncTransforms();
        Require(melee.target, "melee has no target");
        var sightStart=melee.Entity.HasLineOfSight(melee.target, true, melee.eyeHeight, melee.obstructionMask);
        var path=new NavMeshPath();
        Require(melee.Agent.CalculatePath(playerSite,path) && path.status==NavMeshPathStatus.PathComplete && path.corners.Length>=3,"missing obstacle detour: " + string.Join(";", path.corners.Select(p=>p.ToString("F2"))));
        Require(!sightStart,"cover did not obstruct initial line of sight");
        bool attacked=false,throughWall=false,stoneThrough=false,meleeThrough=false,rangedAttacked=false;
        float meleeTravel=0,stoneTravel=0,stoneSide=0,meleeSide=0;
        Vector3 previous=actorSite, stonePrev=carrier.transform.position;
        melee.onAttackStarted.AddListener(_=>{
            attacked=true;
            if (!melee.Entity.HasLineOfSight(melee.target, true, melee.eyeHeight, melee.obstructionMask)) throughWall=true;
        });
        ranged.onAttackStarted.AddListener(_=>rangedAttacked=true);
        Log($"room={room.name} player={loc.PlayerFloorPosition:F3} actor={melee.transform.position:F3} eye={melee.target.position:F3} straight={Vector3.Distance(playerSite,actorSite):F3} attackRange={melee.attackDistance:F3} sight={sightStart} detour={string.Join(";", path.corners.Select(p=>p.ToString("F3")))}");
        for (int step=0; step<620; step++){
            await Awaitable.FixedUpdateAsync();
            Vector3 curr=melee.transform.position, sc=carrier.transform.position;
            meleeTravel+=Vector3.Distance(previous,curr); stoneTravel+=Vector3.Distance(stonePrev,sc);
            previous=curr;stonePrev=sc;
            meleeSide=Mathf.Max(meleeSide,Mathf.Abs(curr.x-actorSite.x));
            stoneSide=Mathf.Max(stoneSide,Mathf.Abs(sc.x-carrierStart.x));
            meleeThrough|=cover.GetComponent<BoxCollider>().bounds.Contains(curr+Vector3.up);
            stoneThrough|=carrierCover.GetComponent<BoxCollider>().bounds.Contains(sc+Vector3.up);
            if(step%100==0) Log($"step={step} melee={curr:F2} status={melee.Status} detected={melee.HasTarget} stop={melee.Agent.stoppingDistance:F2} carrier={sc:F2} carrierStatus={carrier.Status} ranged={ranged.Status}");
        }
        Log($"meleeTravel={meleeTravel:F3} lateral={meleeSide:F3} attacked={attacked} wallHit={throughWall} bodyInCover={meleeThrough} carrierTravel={stoneTravel:F3} carrierSide={stoneSide:F3} carrierBodyInCover={stoneThrough} rangedStarted={rangedAttacked}");
        Require(meleeSide>.45f && attacked && !throughWall && !meleeThrough,"melee stuck or invalid attack at reachable cover");
        Require(stoneTravel>1.6f && stoneSide>.4f && !stoneThrough,"carrier failed to navigate around its cover");
        Log(NarutoVR.SealCombat.Editor.EnemyDetectionChecks.Run());
        Log(NarutoVR.SealCombat.Editor.EnemyAttackChecks.Run());
        Log("PASS production chapter altar + actual leases with reachable injected covers");
    }
}