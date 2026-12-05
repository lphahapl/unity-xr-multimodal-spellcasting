using System;
using System.Collections;
using System.IO;
using System.Linq;
using NarutoVR.SealCombat.Enemies;
using NarutoVR.SealCombat.Rpg;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NarutoVR.SealCombat.Editor
{
    // Entry: -batchmode -executeMethod NarutoVR.SealCombat.Editor.Chapter02AltarEntryPlayChecks.Run
    // CH02_ALTAR_BASELINE=1 labels a red run; both runs assert the same required behaviour.
    [InitializeOnLoad]
    public static class Chapter02AltarEntryPlayChecks
    {
        const string Key = "Chapter02.AltarEntry.Play.1128";
        const string ScenePath = "Assets/Scene/Chapter02_SuspendedPath.unity";
        static readonly bool Baseline = Environment.GetEnvironmentVariable("CH02_ALTAR_BASELINE") == "1";
        static string Report => Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,
            "altar-entry-" + (Baseline ? "red" : "green") + ".txt");
        static IEnumerator routine;
        static double deadline;
        static int failures, frame;
        static LinearRpgController player;
        static RpgLocomotionController move;
        static CombatRoomEncounter room;
        static Chapter02BridgeEquipment lesson;
        static double sampleTime;
        static float laneX, floorY;
        static float? firstInside;
        static int warps;

        static Chapter02AltarEntryPlayChecks() => EditorApplication.update += Poll;
        public static void Run()
        {
            if (!Application.isBatchMode || Path.GetFileName(Directory.GetParent(Application.dataPath).FullName) != "Project")
                throw new InvalidOperationException("Requires the isolated Project batch editor.");
            EditorSceneManager.OpenScene(ScenePath);
            player = Object.FindFirstObjectByType<LinearRpgController>();
            player.autoLoad = false;
            player.saveFileName = "qa-altar-entry-" + Guid.NewGuid().ToString("N") + ".json";
            SessionState.SetString(Key + ".save", player.saveFileName);
            if (player.skills && player.skills.voice) player.skills.voice.autoStartInEditor = false;
            if (UnityEngine.XR.Management.XRGeneralSettings.Instance)
                UnityEngine.XR.Management.XRGeneralSettings.Instance.InitManagerOnStart = false;
            File.WriteAllText(Report, $"Unity {Application.unityVersion}; {ScenePath}; baseline={Baseline}\n");
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static void Poll()
        {
            if (!SessionState.GetBool(Key,false) || !Application.isPlaying || !EditorApplication.isPlaying ||
                EditorApplication.isCompiling || frame == Time.frameCount) return;
            frame = Time.frameCount;
            try
            {
                if (routine == null) { deadline = EditorApplication.timeSinceStartup + 240; routine = RunCases(); }
                if (EditorApplication.timeSinceStartup > deadline)
                    throw new TimeoutException($"Timed out: {player?.Status} / {move?.Status} / {room?.Status}");
                if (!routine.MoveNext()) Finish();
            }
            catch (Exception e) { failures++; Log("ERROR " + e); Finish(); }
        }

        static void Log(string message) => File.AppendAllText(Report, message + "\n");
        static void Expect(bool ok,string what) { if (!ok) failures++; Log((ok ? "PASS " : "FAIL ") + what); }
        static void Need(bool ok,string what) { if (!ok) throw new InvalidOperationException(what); }
        static void Finish()
        {
            Log(failures == 0 ? "PASS END" : "FAIL END " + failures);
            SessionState.EraseBool(Key);
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static IEnumerator RunCases()
        {
            player = Object.FindFirstObjectByType<LinearRpgController>();
            lesson = Object.FindFirstObjectByType<Chapter02BridgeEquipment>();
            room = Object.FindObjectsByType<CombatRoomEncounter>(FindObjectsSortMode.None)
                .Single(r => r.spawnPoints != null && r.spawnPoints.Any(s => s.enemyId == "stone-carrier"));
            move = player.locomotion;
            while (!player.CanAct) yield return null;
            Need(Path.GetFileName(player.SavePath) == SessionState.GetString(Key + ".save","") && player.StageIndex == 0,
                "Fresh, private chapter save required.");
            var st = (Chapter02PassageStage)lesson.drawingStage;
            var near = lesson.repairedDeck.transform.TransformPoint(st.nearLanding);
            var far = lesson.repairedDeck.transform.TransformPoint(st.farLanding);
            laneX = (near.x + far.x) * .5f;
            floorY = (near.y + far.y) * .5f;
            Log($"banks {near:F3} -> {far:F3}; room geometry {room.area.bounds}; head={move.head.position:F3} spawn={move.PlayerFloorPosition:F3}");
            Need(Mathf.Abs(laneX+9.121365f)<.10f && Mathf.Abs(floorY-80)<.10f && near.z>55 && far.z<55, "Expected signed upper bridge lane.");
            Expect(lesson.brokenBarrier.activeInHierarchy && !Road() && !room.PlayerInside, "Fresh broken bridge and inactive altar at entrance");
            Need(player.SaveCheckpoint(), "fresh checkpoint: " + player.Status);
            var fresh = File.ReadAllText(player.SavePath);
            // Inject only the two completed lesson IDs into this fresh private v2 save.
            // The game's normal restore must supply the actual bridge collider and original entrance checkpoint.
            var env = JsonUtility.FromJson<SaveEnvelope>(fresh);
            for (int i=0;i<2;i++)
            {
                var stage=player.StageAt(i);
                Need(stage.stageId == (i==0 ? "CH02_BRIDGE_APPROACH" : "CH02_BRIDGE_DRAW") &&
                    stage.rewardCurrency==0 && stage.unlockSkillIds.Length==0, "Chapter lesson contract changed.");
                env.progress.completedStageIds.Add(stage.stageId);
                env.progress.claimedRewardIds.Add("reward." + stage.stageId);
            }
            env.progress.checkpointId=player.CheckpointAt(2).nodeId;
            string repaired=JsonUtility.ToJson(env,true);
            move.MovementCommitted += m => { if(m.Kind==PlayerMovementKind.Navigation) warps++; };
            foreach (ExplorationMovement mode in new[]{ExplorationMovement.PointWalk,ExplorationMovement.AutoWalk,ExplorationMovement.Teleport})
            {
                File.WriteAllText(player.SavePath,fresh);
                Need(player.RestoreCheckpoint(),"broken restore: " + player.Status);
                yield return null; yield return null;
                Need(!Road() && player.StageIndex == 0,"Broken restore retained a road.");
                StartMode(mode);
                bool atNear = Target(59f,"near approach");
                Expect(atNear, mode+" approaches near bank using real navigation");
                bool crossedBroken=Target(51.7f,"broken crossing attempt",false);
                Expect(!crossedBroken && move.PlayerFloorPosition.z>55 && !room.PlayerInside,
                    mode+" broken bridge prevents actual crossing");
                File.WriteAllText(player.SavePath,repaired);
                Need(player.RestoreCheckpoint(),"repaired restore: " + player.Status);
                yield return null; yield return null;
                var road=Road();
                Need(road && road.Progress>=1 && road.GetComponent<BoxCollider>().enabled &&
                    !lesson.brokenBarrier.activeInHierarchy && player.StageIndex==2, "The chapter restore did not materialize the completed bridge.");
                Need(Vector3.Distance(move.PlayerFloorPosition,player.CheckpointAt(2).floorPosition)<.10f,"Incorrect source checkpoint");
                Log($"RESTORE {mode} {player.CurrentStageCheckpoint.nodeId} feet={move.PlayerFloorPosition:F3} road={road.name}");
                StartMode(mode);
                Expect(Target(59f,"near approach"),mode+" repaired near-bank approach");
                bool onBridge=Target(55f,"bridge midpoint");
                var beneath=Physics.Raycast(move.PlayerFloorPosition+Vector3.up*.18f,Vector3.down,out var hit,.5f,
                    move.floorLayers,QueryTriggerInteraction.Ignore) ? hit.collider : null;
                Expect(onBridge && beneath && beneath.GetComponent<PassageGlyphRoad>()==road &&
                    !room.PlayerInside && firstInside==null,mode+" actual spell floor at z55, encounter still off");
                bool beyond=Target(52f,"beyond far socket");
                Expect(beyond && !room.PlayerInside && firstInside==null,mode+" far side before altar entry");
                bool atLanding=Target(49.8f,"altar entry");
                Expect(atLanding && firstInside.HasValue && firstInside.Value>=49.5f && firstInside.Value<=50.55f,
                    mode+" first entry on the far bank around z50; actual="+firstInside);
                if (!firstInside.HasValue)
                {
                    // Continue on the same production navigation path, retaining the observed previous threshold.
                    Target(46f,"old threshold approach");
                    Target(41.4f,"before old threshold");
                    Target(40.8f,"after old threshold");
                }
                var until=EditorApplication.timeSinceStartup+12;
                while (room.PlayerInside && (!room.HasStarted || room.enemies.Length !=3 || !move.EncounterCombat) &&
                    EditorApplication.timeSinceStartup<until) yield return null;
                Log($"ACTUAL {mode} firstInsideZ={firstInside} feet={move.PlayerFloorPosition:F3}, in={room.PlayerInside}, started={room.HasStarted}, combat={move.EncounterCombat}, actors={room.enemies.Length}, navigationWarps={warps}");
                Expect(room.HasStarted && move.EncounterCombat && room.enemies.Length==3 &&
                    room.enemies.All(e=>e && e.target==move.head),mode+" three real altar enemies target the runtime head in combat");
                Expect(mode==ExplorationMovement.Teleport ? warps>=3 : warps==0,mode+" movement event count "+warps);
                if (!Baseline && mode == ExplorationMovement.Teleport && room.HasStarted)
                {
                    var checks = VerifyAltarCompletion();
                    while (checks.MoveNext()) yield return checks.Current;
                }
            }
        }

        static IEnumerator VerifyAltarCompletion()
        {
            var combatants = room.enemies.Where(enemy => enemy && !enemy.GetComponent<StoneCarrier>()).ToArray();
            Need(combatants.Length == 2, "Expected one melee guard and one ranged guard.");
            var altarEntry = move.PlayerFloorPosition;
            bool firstAttackLegal = false;
            bool observedAttack = false;
            float attackTime = 0;
            float arrivalTime = Time.time;
            foreach (var enemy in combatants)
                enemy.onAttackStarted.AddListener(_ =>
                {
                    if (observedAttack) return;
                    observedAttack = true;
                    var feetDelta = move.PlayerFloorPosition - enemy.transform.position;
                    float distance = enemy.Entity.RangedAttack ? feetDelta.magnitude :
                        Vector3.ProjectOnPlane(feetDelta, Vector3.up).magnitude;
                    firstAttackLegal = distance <= enemy.attackDistance + .025f &&
                        enemy.Entity.HasLineOfSight(move.head, enemy.checkLineOfSight, enemy.eyeHeight, enemy.obstructionMask) &&
                        room.PlayerInside && move.EncounterCombat;
                    attackTime = Time.time - arrivalTime;
                    Log($"ATTACK {enemy.name} distance={distance:F2}/{enemy.attackDistance:F2} elapsed={attackTime:F3}s legal={firstAttackLegal}");
                });
            var alertFrame = Time.frameCount;
            yield return null;
            yield return null;
            Expect(combatants.All(e=>e.HasTarget && e.DetectionReason == "房间入场警戒"),
                $"Entry alerted both combatants by frame {Time.frameCount} (checked from {alertFrame}) at {altarEntry:F3}");
            var carrier = room.enemies.Single(e=>e.GetComponent<StoneCarrier>());
            Expect(carrier.CanReceiveHit && !carrier.HasTarget, "Carrier is vulnerable after entry and retains its non-attacking role.");
            var deadline = Time.time + 15f;
            while (!observedAttack && Time.time < deadline && player.CanAct) yield return null;
            Expect(observedAttack && firstAttackLegal, "First actual attack respects existing range and line of sight.");

            var currentEnemies = room.enemies.ToArray();
            foreach (var enemy in currentEnemies)
                Need(enemy && enemy.Entity.ReceiveHit("qa-altar-clear-"+enemy.GetInstanceID(), 10000, 0, attacker: move.head),
                    "Enemy did not accept controlled clear hit.");
            deadline = Time.time + 12f;
            while (!room.IsComplete && Time.time < deadline) yield return null;
            Need(room.IsComplete && !move.EncounterCombat, "Controlled clear did not leave combat.");
            var cleared = JsonUtility.FromJson<SaveEnvelope>(File.ReadAllText(player.SavePath));
            Expect((bool)(typeof(RpgCheckpointData).GetField("chapter02AltarCleared")?.GetValue(cleared.progress.checkpoint) ?? false), "Clear autosaves the durable altar completion.");

            StartMode(ExplorationMovement.PointWalk);
            bool back = Target(52f, "cleared return to approach");
            bool reenter = Target(49.7f, "cleared return to altar");
            Expect(back && reenter && room.IsComplete && !move.EncounterCombat &&
                room.enemies.All(enemy=>!enemy || enemy.IsDead), "Leaving and reentering after a clear does not start another fight.");

            Need(player.RestoreCheckpoint(), "Post-clear restore: " + player.Status);
            yield return null;
            yield return null;
            var basket = Object.FindFirstObjectByType<Chapter02BasketMotion>();
            Expect(room.IsComplete && room.enemies.Length == 0 && !move.EncounterCombat,
                "Reading the clear save retains completion and does not start new enemy leases.");
            var stone = basket.ballast.Stone;
            Expect(stone && stone.State == BallastStone.Phase.Dropped && !basket.ballast.Boarded &&
                Vector3.Distance(stone.transform.position, ((Transform)typeof(Chapter02BasketMotion).GetField("upperStoneRecovery")?.GetValue(basket)).position) < 1.5f,
                "Reading the upper clear restores one dropped ballast at the authored recovery point.");
            StartMode(ExplorationMovement.Teleport);
            Expect(Target(59f,"reloaded near") && Target(55f,"reloaded bridge") && Target(52f,"reloaded far") &&
                Target(49.7f,"reloaded altar") && room.IsComplete && room.enemies.Length==0 && !move.EncounterCombat,
                "Reaching the altar after reading the clear save stays in exploration.");
        }
        static PassageGlyphRoad Road()=>Object.FindObjectsByType<PassageGlyphRoad>(FindObjectsSortMode.None)
            .SingleOrDefault(r=>Mathf.Abs(r.transform.position.z-55)<.5f && Mathf.Abs(r.transform.position.y-80)<.4f);

        static void StartMode(ExplorationMovement mode)
        {
            firstInside=null;warps=0;
            sampleTime=Math.Max(sampleTime+1,Time.realtimeSinceStartupAsDouble);
            move.SetExplorationMode(mode);
            Physics.SyncTransforms();
        }

        static bool Target(float z,string label,bool recordBlocked=true)
        {
            Vector3 goal=new Vector3(laneX,floorY,z);
            for(int i=0;i<15;i++) Step(false,goal);
            var start=move.PlayerFloorPosition;
            bool reached=false;
            int sampledBucket=Mathf.FloorToInt(start.z);
            for(int i=0;i<1400;i++)
            {
                var feet=move.PlayerFloorPosition;
                if (Vector2.Distance(new Vector2(feet.x,feet.z),new Vector2(goal.x,goal.z))<.055f)
                {reached=true;break;}
                Step(true,goal);
                int bucket=Mathf.FloorToInt(move.PlayerFloorPosition.z);
                if(bucket!=sampledBucket)
                {
                    sampledBucket=bucket;
                    Log($"TRACE {move.ExplorationMode} {label} feet={move.PlayerFloorPosition:F3}, in={room.PlayerInside}, combat={move.EncounterCombat}");
                }
                if(firstInside.HasValue && z<50.5f && room.PlayerInside)
                {
                    // Combat can change locomotion mode on this very sample.
                    reached=Mathf.Abs(move.PlayerFloorPosition.z-z)<.55f;
                    break;
                }
                if(i>200 && Vector3.Distance(start,move.PlayerFloorPosition)<.02f)break;
                if(!recordBlocked && i>450)break;
            }
            Log($"SAMPLE {move.ExplorationMode} {label} goal={goal:F3} actual={move.PlayerFloorPosition:F3} reached={reached} in={room.PlayerInside} combat={move.EncounterCombat} nav={move.Status}");
            return reached;
        }

        static void Step(bool pointed,Vector3 goal)
        {
            sampleTime+=.02;
            var feet=move.PlayerFloorPosition;
            var wrist=move.head.position+new Vector3(0,-.26f,-.08f);
            var direction=move.ExplorationMode==ExplorationMovement.PointWalk
                ? Vector3.ProjectOnPlane(goal-feet,Vector3.up).normalized : (goal-wrist).normalized;
            move.ProcessInput(new NavigationHandInput { leftValid=true,leftObserved=sampleTime,leftIndex=wrist,leftWrist=wrist,
                leftPointing=pointed,leftNavigationPointing=pointed,leftOpen=!pointed,leftRayValid=pointed,
                leftRayOrigin=wrist,leftRayDirection=direction },false,false,sampleTime);
            Physics.SyncTransforms();room.TickEncounter();
            if(room.PlayerInside && !firstInside.HasValue)
            {
                firstInside=move.PlayerFloorPosition.z;
                Log($"ENTRY {move.ExplorationMode} feet={move.PlayerFloorPosition:F3} head={move.head.position:F3}");
            }
        }
    }
}
