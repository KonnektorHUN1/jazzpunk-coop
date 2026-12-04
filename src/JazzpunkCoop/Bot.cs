using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace JazzpunkCoop
{
    // Test bot for two-client runs. All times are seconds after the local player appears in a level.
    //   -botWalk <start>     walk a 4 m square (with yaw turns) starting at <start>, then stand still
    //   -botReport <file>    append one line per second: local level/pos and every puppet
    //   -botShot <t> <file>  at <t>, render a screenshot of the first puppet from 3 m in front of it
    //   -botQuitAfter <t>    quit at <t>
    public class Bot : MonoBehaviour
    {
        float _walkAt = -1, _shotAt = -1, _quitAt = -1, _quitAbs = -1; string _report, _shotFile;
        float _levelT0 = -1; string _level; bool _walked, _shot;
        float _nextReport; Vector3 _walkOrigin; int _walkLeg = -1; float _legT;
        Camera _shotCam;
        float _exitAt = -1; bool _exited;
        float _saveCmpAt = -1; bool _saveCmpAtDone;
        float _stepIntoAt = -1; bool _steppedInto;
        float _storyAt = -1; int _storyMax = 10; float _nextStory; int _storyIdx = -1; readonly List<GameObject> _storyTargets = new List<GameObject>();
        float _saveCmpDelay = -1; bool _saveCmpSent; float _save2At = -1; int _saveCmpN = 1;
        float _gameSaveAt = -1, _gameLoadAt = -1; string _gameFile = "cooptest"; bool _gameSaved, _gameLoaded;
        float _actAt = -1; int _actMax = 15; float _nextAct; int _actIdx = -1; float _checkpointAt = -1; bool _checkpointed;
        readonly List<GameObject> _actTargets = new List<GameObject>();
        readonly Dictionary<string, string> _before = new Dictionary<string, string>();
        readonly Dictionary<string, GameObject> _seen = new Dictionary<string, GameObject>();
        readonly List<string> _order = new List<string>();

        void Start() { if (Coop.I != null) Coop.I.Bot = this; }

        void Awake()
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == "-botWalk" && i + 1 < a.Length) _walkAt = float.Parse(a[i + 1]);
                if (a[i] == "-botReport" && i + 1 < a.Length) _report = a[i + 1];
                if (a[i] == "-botShot" && i + 2 < a.Length) { _shotAt = float.Parse(a[i + 1]); _shotFile = a[i + 2]; }
                if (a[i] == "-botQuitAfter" && i + 1 < a.Length) _quitAt = float.Parse(a[i + 1]);
                if (a[i] == "-botStepInto" && i + 1 < a.Length) _stepIntoAt = float.Parse(a[i + 1]);
                if (a[i] == "-botSaveCmpAt" && i + 1 < a.Length) _saveCmpAt = float.Parse(a[i + 1]);
                if (a[i] == "-botStory" && i + 2 < a.Length) { _storyAt = float.Parse(a[i + 1]); _storyMax = int.Parse(a[i + 2]); }
                if (a[i] == "-botSaveCmp" && i + 1 < a.Length) _saveCmpDelay = float.Parse(a[i + 1]);
                if (a[i] == "-botSaveCmpN" && i + 1 < a.Length) _saveCmpN = int.Parse(a[i + 1]);
                if (a[i] == "-botGameSave" && i + 1 < a.Length) _gameSaveAt = float.Parse(a[i + 1]);
                if (a[i] == "-botGameLoad" && i + 1 < a.Length) _gameLoadAt = float.Parse(a[i + 1]);
                if (a[i] == "-botExit" && i + 1 < a.Length) _exitAt = float.Parse(a[i + 1]);
                if (a[i] == "-botInteract" && i + 2 < a.Length) { _actAt = float.Parse(a[i + 1]); _actMax = int.Parse(a[i + 2]); }
            }
        }

        void Line(string s)
        {
            if (_report == null) return;
            File.AppendAllText(_report, s + "\n");
        }

        static string V(Vector3 v) { return v.x.ToString("F3") + "," + v.y.ToString("F3") + "," + v.z.ToString("F3"); }

        void Update()
        {
            // Quit timer runs even after the connection is gone (a client that loses the host resets to offline).
            if (_quitAbs > 0 && Time.realtimeSinceStartup >= _quitAbs) { _quitAbs = -1; Line("QUIT"); Application.Quit(); return; }
            var coop = Coop.I; if (coop == null || coop.Net == null) return;
            var pc = coop.LocalPlayer;
            if (pc == null) { _levelT0 = -1; return; }
            if (_levelT0 < 0 || _level != Application.loadedLevelName)
            {
                _levelT0 = Time.realtimeSinceStartup; _level = Application.loadedLevelName;
                if (_quitAt >= 0 && _quitAbs < 0) _quitAbs = _levelT0 + _quitAt;
                Line("LEVEL " + _level + " id=" + coop.Net.LocalId);
            }
            float t = Time.realtimeSinceStartup - _levelT0;

            if (_walkAt >= 0 && !_walked && t >= _walkAt) Walk(pc, t);

            if (_shotAt >= 0 && !_shot && t >= _shotAt) { _shot = true; Shot(coop); }

            foreach (var sl in StorySync.TakeLog()) Line("STORYSYNC " + sl);
            if (_stepIntoAt >= 0 && !_steppedInto && t >= _stepIntoAt)
            {
                // Collision QA: stand exactly where the host's puppet stands; push-apart must move us out.
                foreach (var p in coop.Puppets.Values)
                    if (p && p.gameObject.activeSelf) { _steppedInto = true; pc.transform.position = p.ShownPlayerPos; Line("STEPINTO puppet " + p.Id + " at " + V(p.ShownPlayerPos)); break; }
            }
            if (_saveCmpAt >= 0 && !_saveCmpAtDone && t >= _saveCmpAt)
            {
                _saveCmpAtDone = true;
                coop.Net.Broadcast(Net.Build(MsgType.Checkpoint, w => w.Write("savecmp")), -1);
                OnCheckpoint("savecmp");
            }
            if (_storyAt >= 0 && t >= _storyAt && Time.realtimeSinceStartup >= _nextStory && _storyIdx < _storyTargets.Count) StoryStep();
            if (_gameSaveAt >= 0 && !_gameSaved && t >= _gameSaveAt) { _gameSaved = true; ConsoleModes.SaveGame(_gameFile); Line("GAMESAVE " + _gameFile); }
            if (_gameLoadAt >= 0 && !_gameLoaded && _gameSaved && t >= _gameLoadAt) { _gameLoaded = true; Line("GAMELOAD " + _gameFile); ConsoleModes.LoadGame(_gameFile); }
            if (_saveCmpDelay >= 0 && !_saveCmpSent && coop.SnapshotDoneAt > 0 && !Snapshot.ClientApplying && Snapshot.AppliedCount + (Snapshot.NoSnapshot ? Snapshot.Ignored : 0) >= _saveCmpN
                && Application.loadedLevelName == coop.HostLevel && Time.realtimeSinceStartup - coop.SnapshotDoneAt >= _saveCmpDelay)
            {
                _saveCmpSent = true;
                coop.Net.Broadcast(Net.Build(MsgType.Checkpoint, w => w.Write("savecmp")), -1);
                OnCheckpoint("savecmp");
            }

            if (_save2At >= 0 && Time.realtimeSinceStartup >= _save2At)
            {
                _save2At = -1;
                foreach (var l in Snapshot.VerifyDump()) Line("SAVE2 " + l);
                Line("SAVE2END");
            }

            if (_exitAt >= 0 && !_exited && t >= _exitAt)
            {
                _exited = true;
                var tl = FindObjectOfType(typeof(Trigger_Level)) as Trigger_Level;
                if (tl) { Line("EXIT trigger " + ObjectId.Of(tl.gameObject) + " -> " + tl._levelStr); tl.SendMessage("ForceTrigger"); }
                else Line("EXIT none: no Trigger_Level in " + _level);
            }

            if (_actAt >= 0 && t >= _actAt && Time.realtimeSinceStartup >= _nextAct && !_checkpointed) InteractStep(coop);
            if (_checkpointAt >= 0 && Time.realtimeSinceStartup >= _checkpointAt && !_checkpointed)
            {
                _checkpointed = true;
                coop.Net.Broadcast(Net.Build(MsgType.Checkpoint, w => w.Write("sig")), -1);
                OnCheckpoint("sig");
            }

            if (_report != null && Time.realtimeSinceStartup >= _nextReport)
            {
                _nextReport = Time.realtimeSinceStartup + 1f;
                var sb = new StringBuilder();
                sb.Append("T " + t.ToString("F1") + " level=" + _level + " id=" + coop.Net.LocalId + " pos=" + V(pc.transform.position) + " yaw=" + pc.transform.eulerAngles.y.ToString("F1"));
                foreach (var p in coop.Puppets.Values)
                    if (p) sb.Append(" | puppet id=" + p.Id + " kind=" + p.Kind + " active=" + p.gameObject.activeSelf + " shown=" + V(p.ShownPlayerPos) + " yaw=" + p.transform.eulerAngles.y.ToString("F1"));
                foreach (var s in coop.Remote.Values)
                    sb.Append(" | remote id=" + s.Id + " level=" + s.Level + " pos=" + V(s.Pos) + " age=" + (Time.realtimeSinceStartup - s.ReceivedAt).ToString("F2"));
                Line(sb.ToString());
            }

        }

        void Walk(PlayerController pc, float t)
        {
            var cc = pc.GetComponent<CharacterController>();
            if (_walkLeg < 0) { _walkLeg = 0; _legT = 0; _walkOrigin = pc.transform.position; Line("WALK start " + V(_walkOrigin)); }
            Vector3[] dirs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            const float legTime = 2f, speed = 2f; // 4 m per leg
            _legT += Time.deltaTime;
            Vector3 d = dirs[_walkLeg] * speed * Time.deltaTime;
            if (cc) cc.Move(d); else pc.transform.position += d;
            pc.transform.rotation = Quaternion.Euler(0, _walkLeg * 90f, 0);
            if (_legT >= legTime)
            {
                _walkLeg++; _legT = 0;
                if (_walkLeg >= 4) { _walked = true; Line("WALK done " + V(pc.transform.position)); }
            }
        }

        // Host bot: use up to N "world" objects through the same path as a real key press.
        void InteractStep(Coop coop)
        {
            _nextAct = Time.realtimeSinceStartup + 2.5f;
            if (_actIdx < 0)
            {
                var ids = new SortedDictionary<string, GameObject>(StringComparer.Ordinal);
                foreach (Collider c in FindObjectsOfType(typeof(Collider)))
                {
                    if (!c || !c.gameObject.activeInHierarchy || c.GetComponent<Puppet>()) continue;
                    if (Interactions.PolicyOf(c.gameObject) != "world") continue;
                    string id = ObjectId.Of(c.gameObject);
                    if (!ids.ContainsKey(id)) ids[id] = c.gameObject;
                }
                // One object per receiving script class, so a run covers many kinds of interaction.
                var classes = new HashSet<string>();
                foreach (var kv in ids)
                {
                    if (_actTargets.Count >= _actMax) break;
                    string key = "";
                    foreach (MonoBehaviour m in kv.Value.GetComponents<MonoBehaviour>()) if (m && PolicyTable.ByClass.ContainsKey(m.GetType().Name)) key += m.GetType().Name + ",";
                    if (!classes.Add(key)) continue;
                    _actTargets.Add(kv.Value);
                    Line("PICK " + kv.Key + " classes=" + key);
                }
                Line("ACTLIST " + ids.Count + " world candidates, using " + _actTargets.Count);
                _actIdx = 0;
            }
            if (_actIdx >= _actTargets.Count)
            {
                if (_checkpointAt < 0) _checkpointAt = Time.realtimeSinceStartup + 4f;
                return;
            }
            var go = _actTargets[_actIdx++];
            if (!go) { Line("ACT gone"); return; }
            string oid = ObjectId.Of(go);
            Remember(oid, go);
            bool runLocal = Interactions.Local(go);
            if (runLocal) go.SendMessage("Activate", SendMessageOptions.DontRequireReceiver);
            Line("ACT " + oid + " local=" + runLocal);
        }

        void Remember(string id, GameObject go)
        {
            if (_before.ContainsKey(id)) return;
            _before[id] = Interactions.Signature(go); _seen[id] = go; _order.Add(id);
        }

        public void BeforeRemote(string id, GameObject go) { Remember(id, go); }

        static bool HasMethod(Type t, string n)
        {
            return t.GetMethod(n, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) != null;
        }

        // Host bot: use objects whose scripts both react to "use" and save state (story progress).
        void StoryStep()
        {
            _nextStory = Time.realtimeSinceStartup + 3f;
            if (_storyIdx < 0)
            {
                var ids = new SortedDictionary<string, GameObject>(StringComparer.Ordinal);
                foreach (MonoBehaviour m in FindObjectsOfType(typeof(MonoBehaviour)))
                {
                    if (!m || !m.gameObject.activeInHierarchy || m.GetComponent<Puppet>() || m is PlayerController) continue;
                    var ty = m.GetType();
                    if (!HasMethod(ty, "Save") || !HasMethod(ty, "Activate")) continue;
                    if (Interactions.PolicyOf(m.gameObject) == "level") continue;
                    ids[ObjectId.Of(m.gameObject)] = m.gameObject;
                }
                foreach (var kv in ids) { if (_storyTargets.Count >= _storyMax) break; _storyTargets.Add(kv.Value); Line("STORYPICK " + kv.Key + " policy=" + Interactions.PolicyOf(kv.Value)); }
                Line("STORYLIST " + ids.Count + " saveable+usable, using " + _storyTargets.Count);
                _storyIdx = 0;
                return;
            }
            var go = _storyTargets[_storyIdx++];
            if (!go) { Line("STORY gone"); return; }
            bool runLocal = Interactions.Local(go);
            if (runLocal) go.SendMessage("Activate", SendMessageOptions.DontRequireReceiver);
            Line("STORY " + ObjectId.Of(go) + " local=" + runLocal);
            if (_storyIdx >= _storyTargets.Count) Line("STORYDONE");
        }

        public void OnCheckpoint(string tag)
        {
            if (tag == "savecmp")
            {
                var dump = Snapshot.VerifyDump();
                foreach (var l in dump) Line("SAVE " + l);
                Line("PRIVATEKEYS " + string.Join(",", StorySync.PrivateKeyList().ToArray()));
                if (Snapshot.LoadedKeys.Count > 0) Line("LOADEDKEYS " + string.Join(",", new List<string>(Snapshot.LoadedKeys.Keys).ToArray()));
                _save2At = Time.realtimeSinceStartup + 3f; // second dump: keys that change on their own are ambient
                Line("SAVEEND " + dump.Count + " keys, snapshotsApplied=" + Snapshot.AppliedCount + " sent=" + Snapshot.Sent + " noSnapshot=" + Snapshot.NoSnapshot + " level=" + Application.loadedLevelName
                    + " storySent=" + StorySync.Sent + " storyReceived=" + StorySync.Received + " storyApplied=" + StorySync.Applied + "/" + StorySync.AppliedKeys + " storyUnknown=" + StorySync.Unknown + " ambient=" + StorySync.AmbientCount + " noStory=" + StorySync.Disabled);
                return;
            }
            _checkpointed = true;
            foreach (var id in _order)
            {
                var go = _seen[id];
                Line("SIG " + id + "	" + _before[id] + "	" + (go ? Interactions.Signature(go) : "GONE"));
            }
            Line("STATS sent=" + Interactions.Sent + " received=" + Interactions.Received + " applied=" + Interactions.Applied + " unresolved=" + Interactions.Unresolved + " noReplay=" + Interactions.NoReplay);
        }

        void ClearFaceCam() { Puppet.FaceCam = null; }

        void Shot(Coop coop)
        {
            Puppet target = null;
            foreach (var p in coop.Puppets.Values) if (p && p.gameObject.activeSelf) { target = p; break; }
            if (!target) { Line("SHOT none: no puppet"); return; }
            var go = new GameObject("coop_bot_cam");
            _shotCam = go.AddComponent<Camera>();
            _shotCam.depth = 100; _shotCam.fieldOfView = 60;
            // Shoot from the direction of the local player (known open space), at most 3 m out.
            var me = coop.LocalPlayer.transform.position;
            Vector3 dir = me - target.transform.position; dir.y = 0;
            float dd = Mathf.Min(3f, dir.magnitude);
            if (dd < 0.5f) { dir = target.transform.forward; dd = 3f; }
            go.transform.position = target.transform.position + dir.normalized * dd + Vector3.up * 0.3f;
            Puppet.FaceCam = _shotCam;
            go.transform.LookAt(target.transform.position);
            Application.CaptureScreenshot(_shotFile);
            Line("SHOT " + _shotFile + " target=" + target.Id + " kind=" + target.Kind);
            Destroy(go, 1f);
            Invoke("ClearFaceCam", 1f);
        }
    }
}
