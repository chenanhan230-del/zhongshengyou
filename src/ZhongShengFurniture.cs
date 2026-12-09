using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZhongShengFurniture
{
    public static class Loader
    {
        private static FurnitureModHost _host;

        public static void Init()
        {
            if (_host != null) return;
            var root = new GameObject("ZhongShengFurniture");
            UnityEngine.Object.DontDestroyOnLoad(root);
            _host = root.AddComponent<FurnitureModHost>();
            Debug.Log("[ZSF] Loader.Init ok · Piano Phase 1");
        }
    }

    [DefaultExecutionOrder(-1050)]
    public sealed class FurnitureModHost : MonoBehaviour
    {
        private static readonly FieldInfo NativeMenus = typeof(GameUI_BaseAction_Main)
            .GetField("s_currentUISet", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly FieldInfo ScenePressed = typeof(TouchEventManager)
            .GetField("m_isMouseDown", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SceneHold = typeof(TouchEventManager)
            .GetField("m_holdTimer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo MoveEnd = typeof(Character)
            .GetField("m_moveEndEvent", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly object NoPress = false, NoHold = 0f;
        private const int PianoGoodsId = 2067, ManualRewardNotes = 24, PageSize = 4;
        private const double ScheduleLead = .105;
        private const float LowerStageMargin = 120f;

        private readonly Dictionary<int, Finger> _fingers = new Dictionary<int, Finger>(10);
        private readonly Vector3[] _corners = new Vector3[4];
        private readonly System.Random _variation = new System.Random();
        private readonly CanonNotes _canon = new CanonNotes();
        private readonly List<Listener> _audience = new List<Listener>(4);
        private readonly HashSet<Npc> _invited = new HashSet<Npc>();
        private readonly bool[] _lit = new bool[PianoNote.Count];
        private readonly Rect[] _keys = new Rect[PianoNote.Count];
        private readonly Choice[] _choices = new Choice[16];
        private readonly string[] _noteNames = new string[PianoNote.Count];
        private ProceduralPianoSynth _synth;
        private List<PianoScore> _songs;
        private volatile PianoCatalog.Import _import;
        private bool _scanning, _scanned, _showLibrary;
        private string _importStatus, _status, _skillLabel, _warming;
        private int _builtInCount, _voiceCount, _octave = 1, _page, _choiceCount, _manualNotes, _stars, _skillLevel = -1;
        private GameUI_BaseAction_Main _nativeMenu;
        private RectTransform _nativeCell;
        private Canvas _nativeCanvas;
        private Vector2 _nativeSize, _extendedSize;
        private int _nativeColumns, _extendedColumns;
        private Rect _pad, _keyboard, _entry;
        private Player _player;
        private Goods _piano;
        private GameScene _scene;
        private Skill _music;
        private Vector2 _position;
        private bool _open;
        private float _nextMenuScan, _arriveBy, _nextAudienceCheck, _canonStarted, _lastManualNote, _lastCanon;
        private bool _isCanon;
        private AudioSource _bgm;
        private bool _bgmWasMuted;
        private PianoScore _score;
        private PianoNote[] _performance;
        private int _nextNote;
        private double _scoreStart, _scoreEnd;
        private int _playedNotes;
        private Texture2D _noteTexture;
        private Sprite _noteIcon;
        private static Func<Npc, int> _holdAudience;
        private static Action<Player, string, int> _reportHighlight;
        private static Func<Npc, int, int> _audienceStatus;
        private static Action<Npc, int> _releaseAudience;
        private static bool _audienceBridgeChecked;

        private sealed class Listener
        {
            internal readonly Npc Npc;
            internal readonly PathMovementController Movement;
            internal readonly Character.moveEvent Route = delegate { };
            internal readonly int Token;
            internal readonly float ArriveBy;
            internal float ArrivedAt, StayUntil;
            internal bool Arrived;

            internal Listener(Npc npc, int token, float now)
            {
                Npc = npc;
                Movement = npc.GetComponent<PathMovementController>();
                Token = token;
                ArriveBy = now + 8f;
            }

            internal void StopOwnWalk()
            {
                if (Npc == null || MoveEnd == null || !ReferenceEquals(MoveEnd.GetValue(Npc), Route)) return;
                MoveEnd.SetValue(Npc, null);
                if (Movement != null && Movement.state == PathMovementController.State.Move) Movement.halt();
            }
        }

        private enum Operation { None, Furniture, Close, Free, Library, Lower, Higher, Previous, Next, Reload, Stop, Song }

        private struct Choice
        {
            internal Rect Area;
            internal Operation Operation;
            internal int Index;
            internal string Text;
            internal bool Enabled, Highlight;
        }

        private struct Finger
        {
            internal Choice Choice;
            internal Goods Instrument;
            internal int Key, Voice;
            internal bool PianoKeys;
        }

        private void Start()
        {
            _songs = PianoCatalog.BuiltIn();
            _builtInCount = _songs.Count;
            for (int i = 0; i < _noteNames.Length; i++) _noteNames[i] = PitchNames[i % 12] + (i / 12 + 3);
            gameObject.AddComponent<FurnitureRaycaster>().Host = this;
            _synth = new ProceduralPianoSynth(gameObject);
        }

        private void Update()
        {
            _synth.UploadOne();
            if (_voiceCount != _synth.ReadyCount)
            {
                _voiceCount = _synth.ReadyCount;
                _warming = "音色准备 " + _voiceCount + " / 36";
                if (_voiceCount == PianoNote.Count) Debug.Log("[ZSF] 36 piano clips ready");
            }
            AcceptImports();
            MainGame game = MainGame.instance;
            Player player = game != null && game.onGamePlayStage ? GameWorld.Player : null;
            GameSceneManager manager = player == null ? null : GameWorld.SceneManager;
            GameScene scene = manager == null ? null : manager.currentScene;
            float now = Time.unscaledTime;
            if (_open || _piano != null) CheckSession(game, player, scene, now);
            if (!_open && now >= _nextMenuScan)
            {
                _nextMenuScan = now + .16f;
                UpdateMenu(player, scene);
            }
            _entry = _open ? default(Rect) : EntryBounds();
            if (_open)
            {
                if (_music != null && _music.level != _skillLevel) UpdateSkill();
                Layout();
            }
            else if (_entry.width <= 0 && _fingers.Count == 0) return;

            double dsp = AudioSettings.dspTime;
            ReadTouches(game, dsp);
            if (!_open) return;
            AdvanceSong(dsp);
            _synth.Tick(dsp, _lit);
            foreach (Finger finger in _fingers.Values)
                if (finger.PianoKeys && finger.Key >= PianoNote.First) _lit[finger.Key - PianoNote.First] = true;
            if (_isCanon)
            {
                ObserveAudience(now);
                if (_score == null && (now - _lastManualNote >= 4.2f || now - _canonStarted >= 26f)) FinishCanon();
            }
        }

        private void CheckSession(MainGame game, Player player, GameScene scene, float now)
        {
            if (player != _player || scene != _scene || _piano == null || !_piano.isActiveAndEnabled ||
                !IsWorldAvailable(game, player) || player.onChat)
            {
                ClosePiano();
                return;
            }
            if (_open)
            {
                if ((Feet(player) - _position).sqrMagnitude > .35f * .35f) ClosePiano();
                return;
            }
            var movement = player.GetComponent<PathMovementController>();
            if (IsNear(player, _piano) && (movement == null || movement.state != PathMovementController.State.Move))
                OpenPiano();
            else if (now >= _arriveBy)
            {
                player.say("得先走到钢琴边。", 4);
                ClosePiano();
            }
        }

        private static bool IsWorldAvailable(MainGame game, Player player)
        {
            var world = GameWorldManager.instance;
            return game != null && game.onGamePlayStage && player != null && player.isActiveAndEnabled &&
                world != null && !world.isGamePaused && world.gameAsideCount == 0 && !world.system.player_changeSceneLock;
        }

        private static bool IsPiano(Goods goods)
        {
            if (goods == null) return false;
            string name = goods.uName.str;
            return goods.classID == PianoGoodsId || name == "钢琴" || name == "鋼琴" ||
                (name != null && name.Equals("Piano", StringComparison.OrdinalIgnoreCase));
        }

        private void UpdateMenu(Player player, GameScene scene)
        {
            GameUI_BaseAction_Main pianoMenu = null;
            if (player != null && scene != null && NativeMenus != null && _piano == null)
            {
                var menus = NativeMenus.GetValue(null) as HashSet<GameUI_BaseAction_Main>;
                if (menus != null)
                    foreach (GameUI_BaseAction_Main menu in menus)
                        if (menu != null && menu.isActiveAndEnabled && menu._goods != null &&
                            IsPiano(menu._goods.obj) && menu._goods.obj.locatedScene == scene)
                        {
                            pianoMenu = menu;
                            break;
                        }
            }
            if (_nativeMenu == pianoMenu && _nativeCell != null) return;
            ReleaseMenu();
            if (pianoMenu == null || pianoMenu.content == null || pianoMenu.btn == null || pianoMenu.gridLayoutGroup == null)
                return;
            _nativeMenu = pianoMenu;
            GridLayoutGroup grid = pianoMenu.gridLayoutGroup;
            _nativeColumns = grid.constraintCount;
            _nativeSize = pianoMenu.rectTransform.sizeDelta;
            int oldCells = pianoMenu.content.transform.childCount;
            _extendedColumns = Mathf.Clamp(oldCells + 1, 1, 4);
            _extendedSize = _nativeSize + new Vector2(Mathf.Max(0, _extendedColumns - _nativeColumns) *
                (grid.cellSize.x + grid.spacing.x), oldCells == 4 || oldCells == 8 ? grid.cellSize.y + grid.spacing.y : 0);
            grid.constraintCount = _extendedColumns;
            pianoMenu.rectTransform.sizeDelta = _extendedSize;
            GameObject extra = Instantiate(pianoMenu.btn, pianoMenu.content.transform, false);
            extra.name = "ZhongShengPianoEntry";
            Text label = extra.GetComponentInChildren<Text>(true);
            if (label != null) label.text = "弹奏钢琴";
            foreach (Graphic graphic in extra.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            _nativeCell = extra.GetComponent<RectTransform>();
            _nativeCanvas = extra.GetComponentInParent<Canvas>();
        }

        private void ReleaseMenu()
        {
            if (_nativeCell != null)
            {
                _nativeCell.gameObject.SetActive(false);
                Destroy(_nativeCell.gameObject);
            }
            if (_nativeMenu != null && _nativeMenu.rectTransform != null && _nativeMenu.gridLayoutGroup != null)
            {
                if (_nativeMenu.rectTransform.sizeDelta == _extendedSize) _nativeMenu.rectTransform.sizeDelta = _nativeSize;
                if (_nativeMenu.gridLayoutGroup.constraintCount == _extendedColumns)
                    _nativeMenu.gridLayoutGroup.constraintCount = _nativeColumns;
            }
            _nativeMenu = null;
            _nativeCell = null;
            _nativeCanvas = null;
            _entry = default(Rect);
        }

        private Rect EntryBounds()
        {
            if (_nativeCell == null || !_nativeCell.gameObject.activeInHierarchy || _nativeMenu == null ||
                !_nativeMenu.isActiveAndEnabled) return default(Rect);
            Camera camera = _nativeCanvas != null && _nativeCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null :
                _nativeCanvas != null ? _nativeCanvas.worldCamera ?? Camera.main : Camera.main;
            _nativeCell.GetWorldCorners(_corners);
            Vector2 a = GuiPoint(RectTransformUtility.WorldToScreenPoint(camera, _corners[0]));
            Vector2 b = GuiPoint(RectTransformUtility.WorldToScreenPoint(camera, _corners[2]));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        private static Vector2 Feet(Character character) { return (Vector2)character.transform.position - character.posOffset; }

        private static Vector2 PianoPosition(Goods piano)
        {
            Vector2 position = piano.transform.position;
            if (piano.userPlaceList.Count != 0) position += piano.userPlaceList[0].enterPos;
            return position;
        }

        private static bool IsNear(Player player, Goods piano)
        {
            Vector2 delta = Feet(player) - PianoPosition(piano);
            return player.currentEnterGoods == piano || (Mathf.Abs(delta.x) <= 1.7f && Mathf.Abs(delta.y) < .95f);
        }

        private void BeginPiano(Goods piano)
        {
            Player player = GameWorld.Player;
            GameSceneManager manager = GameWorld.SceneManager;
            GameScene scene = manager == null ? null : manager.currentScene;
            if (!IsWorldAvailable(MainGame.instance, player) || player.onChat || piano == null ||
                piano.locatedScene != scene || !piano.checkPermission(player)) return;
            if (_nativeMenu != null) _nativeMenu.Close();
            ReleaseMenu();
            _player = player;
            _scene = scene;
            _piano = piano;
            if (IsNear(player, piano)) OpenPiano();
            else
            {
                _arriveBy = Time.unscaledTime + 12f;
                if (player.moveTo(PianoPosition(piano) + new Vector2(.38f, .28f)) < 0)
                {
                    player.say("这边走不过去。", 4);
                    ClosePiano();
                }
            }
        }

        private void OpenPiano()
        {
            _open = true;
            _position = Feet(_player);
            _showLibrary = false;
            _page = _manualNotes = 0;
            _status = null;
            _canon.Reset();
            _music = FindMusicSkill(_player.Info, _piano);
            UpdateSkill();
            AudioPlayer native = MainGame.instance.audioPlayer;
            _bgm = native == null ? null : native.audioSource;
            if (_bgm != null)
            {
                _bgmWasMuted = _bgm.mute;
                _bgm.mute = true;
            }
            if (!_scanned) ScanSongs();
            Layout();
            Debug.Log("[ZSF] piano opened scene=" + _scene.sceneID + " skill=" +
                (_music == null ? "none" : _music.skillName.key + " #" + _music.ID) + " stars=" + _stars);
        }

        private static Skill FindMusicSkill(CharacterInfo info, Goods piano)
        {
            Skill skill;
            foreach (var action in piano.actions)
            {
                var effect = action.EffectInfo;
                if (effect == null) continue;
                foreach (var item in effect.effect_SkillExp)
                    if (item.name != null && info.skillDict.TryGetValue(item.name.key, out skill)) return skill;
                SkillClass group;
                if (effect.skillClassName == null || !info.skillClassDict.TryGetValue(effect.skillClassName.key, out group)) continue;
                foreach (Skill candidate in group.subSkillDict.Values)
                    if (candidate.skillName.key == "古典乐" || candidate.skillName.key == "钢琴") return candidate;
                foreach (Skill candidate in group.subSkillDict.Values)
                    if (candidate != null) return candidate;
            }
            if (info.skillDict.TryGetValue("钢琴", out skill) || info.skillDict.TryGetValue("古典乐", out skill) ||
                info.skillDict.TryGetValue("音乐", out skill)) return skill;
            return null;
        }

        private static readonly string[] Ranks = { "未入门", "未入门", "基础", "中级", "高级", "特级", "专业", "大师" };

        private void UpdateSkill()
        {
            _skillLevel = _music == null ? 0 : _music.level;
            int progress = 0;
            global::Func.getEduRankAndLevel(_skillLevel, ref _stars, ref progress);
            _stars = Mathf.Clamp(_stars, 0, 7);
            _skillLabel = (_music == null ? "音乐" : _music.skillName.text) + "　" + Ranks[_stars] + " · " + _stars + " ★";
        }

        private void ClosePiano()
        {
            bool wasOpen = _open;
            _open = false;
            _piano = null;
            _player = null;
            _scene = null;
            _music = null;
            StopScore();
            if (_bgm != null) _bgm.mute = _bgmWasMuted;
            _bgm = null;
            if (wasOpen) Debug.Log("[ZSF] piano closed · native BGM restored");
        }

        private void ScanSongs()
        {
            if (_scanning) return;
            _scanning = true;
            _scanned = true;
            _importStatus = "正在读取 ModMusic 曲谱…";
            string folder = Path.Combine(Application.persistentDataPath, "ModMusic");
            ThreadPool.QueueUserWorkItem(delegate { _import = PianoCatalog.Scan(folder); });
        }

        private void AcceptImports()
        {
            PianoCatalog.Import result = _import;
            if (result == null) return;
            _import = null;
            _scanning = false;
            if (_songs.Count > _builtInCount) _songs.RemoveRange(_builtInCount, _songs.Count - _builtInCount);
            _songs.AddRange(result.Songs);
            _page = Mathf.Clamp(_page, 0, LastPage);
            _importStatus = result.Errors == 0 ? "ModMusic · " + result.Songs.Count + " 首本地曲谱" :
                "本地 " + result.Songs.Count + " 首 · 跳过 " + result.Errors + " 个文件 · " + result.FirstError;
            Debug.Log("[ZSF] scores ready builtin=" + _builtInCount + " imported=" + result.Songs.Count + " errors=" + result.Errors);
        }

        private static Vector2 GuiPoint(Vector2 position) { return new Vector2(position.x, Screen.height - position.y); }

        internal bool Captures(int id, Vector2 screenPoint)
        {
            Vector2 point = GuiPoint(screenPoint);
            return _fingers.ContainsKey(id) || (_open ? _pad.Contains(point) : _entry.Contains(point));
        }

        private void ReadTouches(MainGame game, double dsp)
        {
            int count = Input.touchCount;
            if (count == 0)
            {
                if (Application.isMobilePlatform)
                {
                    foreach (Finger finger in _fingers.Values) _synth.Release(finger.Voice, dsp);
                    _fingers.Clear();
                }
                else if (Input.GetMouseButtonDown(0)) TouchAt(-1, GuiPoint(Input.mousePosition), TouchPhase.Began, dsp);
                else if (Input.GetMouseButtonUp(0)) TouchAt(-1, GuiPoint(Input.mousePosition), TouchPhase.Ended, dsp);
                else if (Input.GetMouseButton(0)) TouchAt(-1, GuiPoint(Input.mousePosition), TouchPhase.Moved, dsp);
                return;
            }
            for (int i = 0; i < count; i++)
            {
                Touch touch = Input.GetTouch(i);
                bool captured = TouchAt(touch.fingerId, GuiPoint(touch.position), touch.phase, dsp);
                if (captured && i == count - 1 && game != null)
                {
                    TouchEventManager manager = game.touchEventManager;
                    if (manager != null)
                    {
                        if (ScenePressed != null) ScenePressed.SetValue(manager, NoPress);
                        if (SceneHold != null) SceneHold.SetValue(manager, NoHold);
                    }
                }
            }
        }

        private bool TouchAt(int id, Vector2 point, TouchPhase phase, double dsp)
        {
            Finger finger;
            if (phase == TouchPhase.Began)
            {
                if (_fingers.TryGetValue(id, out finger)) _synth.Release(finger.Voice, dsp);
                _fingers.Remove(id);
                finger = new Finger { Key = -1 };
                if (_open)
                {
                    if (!_pad.Contains(point)) { ClosePiano(); return false; }
                    finger.PianoKeys = !_showLibrary && _keyboard.Contains(point);
                    finger.Choice = ChoiceAt(point);
                    if (finger.PianoKeys) MoveKey(ref finger, KeyAt(point), dsp);
                }
                else
                {
                    if (!_entry.Contains(point) || _nativeMenu == null || !_nativeMenu.isActiveAndEnabled) return false;
                    finger.Choice = new Choice { Area = _entry, Operation = Operation.Furniture, Enabled = true };
                    finger.Instrument = _nativeMenu._goods.obj;
                }
                _fingers[id] = finger;
                return true;
            }
            if (!_fingers.TryGetValue(id, out finger)) return false;
            if (phase == TouchPhase.Ended || phase == TouchPhase.Canceled)
            {
                _fingers.Remove(id);
                _synth.Release(finger.Voice, dsp);
                if (phase == TouchPhase.Ended && finger.Choice.Enabled && finger.Choice.Area.Contains(point))
                {
                    if (finger.Choice.Operation == Operation.Furniture)
                    {
                        if (!_open && _nativeMenu != null && _nativeMenu.isActiveAndEnabled &&
                            finger.Instrument == _nativeMenu._goods.obj && _entry.Contains(point))
                            BeginPiano(finger.Instrument);
                    }
                    else if (_open)
                    {
                        Choice current = ChoiceAt(point);
                        if (current.Enabled && current.Operation == finger.Choice.Operation && current.Index == finger.Choice.Index)
                            Choose(current, dsp);
                    }
                }
            }
            else if (phase == TouchPhase.Moved && finger.PianoKeys)
            {
                MoveKey(ref finger, _open && !_showLibrary ? KeyAt(point) : -1, dsp);
                _fingers[id] = finger;
            }
            return true;
        }

        private void MoveKey(ref Finger finger, int key, double dsp)
        {
            if (finger.Key == key) return;
            _synth.Release(finger.Voice, dsp);
            finger.Key = key;
            finger.Voice = 0;
            if (key < PianoNote.First || _voiceCount != PianoNote.Count || _showLibrary) return;
            finger.Voice = _synth.Play(key, .79f, dsp, dsp, 0);
            if (finger.Voice == 0) return;
            _lastManualNote = Time.unscaledTime;
            if (++_manualNotes >= ManualRewardNotes)
            {
                _manualNotes = 0;
                Reward(5, 2, "自由弹奏");
            }
            if (_canon.Add(key, dsp)) StartCanon();
        }

        private int LastPage { get { return Mathf.Max(0, (_songs.Count - 1) / PageSize); } }

        private void Choose(Choice choice, double dsp)
        {
            switch (choice.Operation)
            {
                case Operation.Close:
                    if (_isCanon && _score == null) FinishCanon();
                    ClosePiano();
                    break;
                case Operation.Free: StopScore(); _showLibrary = false; break;
                case Operation.Library: StopScore(); _showLibrary = true; break;
                case Operation.Lower: _octave = Mathf.Max(0, _octave - 1); break;
                case Operation.Higher: _octave = Mathf.Min(2, _octave + 1); break;
                case Operation.Previous: _page = Mathf.Max(0, _page - 1); break;
                case Operation.Next: _page = Mathf.Min(LastPage, _page + 1); break;
                case Operation.Reload: ScanSongs(); break;
                case Operation.Stop: StopScore(); _status = "演奏已停止。"; break;
                case Operation.Song: StartScore(choice.Index, dsp); break;
            }
            if (_open) Layout();
        }

        private bool CanPlay(PianoScore score)
        {
            return _voiceCount == PianoNote.Count && score.Tier <= Math.Max(1, _stars);
        }

        private void StartScore(int index, double now)
        {
            if (index < 0 || index >= _songs.Count || !CanPlay(_songs[index])) return;
            StopScore();
            _score = _songs[index];
            _performance = _stars <= 1 ? HesitantTake(_score.Notes) : _score.Notes;
            _scoreStart = now + ScheduleLead + .025;
            _scoreEnd = _scoreStart;
            foreach (PianoNote note in _performance) _scoreEnd = Math.Max(_scoreEnd, _scoreStart + note.Start + note.Duration);
            _scoreEnd += .22;
            _nextNote = _playedNotes = 0;
            _status = _score.Title + "　" + _score.Origin;
            if (_score.Canon) StartCanon();
            Debug.Log("[ZSF] song start · " + _score.Title + " tier=" + _score.Tier + " notes=" + _performance.Length);
        }

        private PianoNote[] HesitantTake(PianoNote[] notes)
        {
            var take = new PianoNote[notes.Length];
            int untilMistake = _variation.Next(8, 16);
            double offset = 0;
            for (int first = 0; first < notes.Length;)
            {
                int end = first + 1;
                while (end < notes.Length && notes[end].Start == notes[first].Start) end++;
                bool miss = --untilMistake == 0 && end < notes.Length;
                if (miss)
                {
                    untilMistake = _variation.Next(15, 25);
                    offset += .09 + _variation.NextDouble() * .11;
                }
                for (int i = first; i < end; i++)
                {
                    PianoNote note = notes[i];
                    int key = note.Key;
                    if (miss && i == end - 1)
                        key += key == PianoNote.First ? 1 : key == PianoNote.Last || _variation.Next(2) == 0 ? -1 : 1;
                    take[i] = new PianoNote(key, note.Start + offset, note.Duration, note.Gain);
                }
                first = end;
            }
            return take;
        }

        private void AdvanceSong(double now)
        {
            if (_score == null) return;
            int sent = 0;
            while (_nextNote < _performance.Length && sent < 48)
            {
                PianoNote note = _performance[_nextNote];
                double start = _scoreStart + note.Start;
                if (start > now + ScheduleLead) break;
                _nextNote++;
                sent++;
                if (now > start + .30) continue;
                if (_synth.Play(note.Key, note.Gain, now, Math.Max(now + .008, start), note.Duration) != 0) _playedNotes++;
            }
            if (_nextNote < _performance.Length || now < _scoreEnd) return;
            PianoScore completed = _score;
            _score = null;
            _performance = null;
            if (_playedNotes > 0)
            {
                Reward(8 + completed.Tier * 4, 2 + completed.Tier, "曲终");
                if (_isCanon) FinishCanon();
                if (completed.Tier >= 4)
                {
                    BindAudience();
                    if (_reportHighlight != null) _reportHighlight(_player, "你弹的《" + completed.Title + "》", completed.Tier + 3);
                }
                Debug.Log("[ZSF] song complete · " + completed.Title + " sounded=" + _playedNotes);
            }
        }

        private void StopScore()
        {
            _score = null;
            _performance = null;
            _isCanon = false;
            _canon.Reset();
            ReleaseAudience("演奏停止", false);
            if (_synth != null) _synth.Stop();
            Array.Clear(_lit, 0, _lit.Length);
        }

        private void Reward(int experience, int mood, string reason)
        {
            if (_player == null) return;
            int actual = _music == null ? 0 : _music.addExp(experience);
            double before = _player.Info.FeelingValue.value;
            _player.Info.FeelingValue.addValue(mood);
            double gained = _player.Info.FeelingValue.value - before;
            _status = reason + " · 音乐经验 +" + actual + " · 心情 +" + gained.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static bool CanListen(Npc npc)
        {
            if (npc == null || !npc.isActiveAndEnabled || npc.onChat || npc.chatTarget != null ||
                npc.currentEnterGoods != null || npc.targetAct != null || npc.immediatelyAct != null ||
                npc.checkOnHardDutyWork()) return false;
            var schedule = npc.currentTaskAction;
            if (schedule != null && (schedule.specialType == global::Role.Action.TaskAction.SpecialType.AutoSleep ||
                schedule.specialType == global::Role.Action.TaskAction.SpecialType.AutoDine ||
                schedule.specialType == global::Role.Action.TaskAction.SpecialType.AutoCook ||
                schedule.specialType == global::Role.Action.TaskAction.SpecialType.Lesson)) return false;
            var action = npc.actController == null ? null : npc.actController.currentAct;
            if (action != null && (action.dutyData != null || action.Type != global::Role.Action.ActionType.Virtual)) return false;
            var movement = npc.GetComponent<PathMovementController>();
            return movement == null || movement.state == PathMovementController.State.Idle;
        }

        private static void BindAudience()
        {
            if (_audienceBridgeChecked) return;
            _audienceBridgeChecked = true;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "ZhongShengMod") continue;
                Type loader = assembly.GetType("ZhongShengMod.Loader");
                if (loader == null) return;
                MethodInfo hold = loader.GetMethod("HoldPianoAudience"), status = loader.GetMethod("PianoAudienceStatus"),
                    release = loader.GetMethod("ReleasePianoAudience");
                if (hold == null || status == null || release == null) return;
                _holdAudience = (Func<Npc, int>)Delegate.CreateDelegate(typeof(Func<Npc, int>), hold);
                _audienceStatus = (Func<Npc, int, int>)Delegate.CreateDelegate(typeof(Func<Npc, int, int>), status);
                _releaseAudience = (Action<Npc, int>)Delegate.CreateDelegate(typeof(Action<Npc, int>), release);
                MethodInfo report = loader.GetMethod("ReportPlayerHighlight", new[] { typeof(Player), typeof(string), typeof(int) });
                if (report != null)
                    _reportHighlight = (Action<Player, string, int>)Delegate.CreateDelegate(typeof(Action<Player, string, int>), report);
                return;
            }
        }

        private void StartCanon()
        {
            float now = Time.unscaledTime;
            if (_isCanon || (_lastCanon > 0 && now - _lastCanon < 12f)) return;
            _isCanon = true;
            _lastCanon = _canonStarted = now;
            _nextAudienceCheck = now;
            _invited.Clear();
            BindAudience();
            InviteAudience(now);
            Debug.Log("[ZSF] Canon cue · listeners=" + _audience.Count + " · shared=" + (_holdAudience != null));
        }

        private void InviteAudience(float now)
        {
            Vector2 piano = PianoPosition(_piano);
            for (int pass = 0; pass < 2 && _invited.Count < 4; pass++)
            {
                foreach (Npc npc in _scene.currentNpcSet)
                {
                    if (_invited.Count >= 4) break;
                    if (_invited.Contains(npc) || !CanListen(npc)) continue;
                    bool family = _player.Info.Family != null && _player.Info.Family == npc.Info.Family;
                    if ((pass == 0) != family || (Feet(npc) - piano).sqrMagnitude > 12f * 12f) continue;
                    int token = _holdAudience == null ? -1 : _holdAudience(npc);
                    if (token == 0) continue;
                    var listener = new Listener(npc, token, now);
                    _audience.Add(listener);
                    int position = _invited.Count;
                    _invited.Add(npc);
                    if (!NearPiano(npc, piano))
                    {
                        float side = (position & 1) == 0 ? 1f : -1f;
                        Vector2 spot = piano + new Vector2(side * (1f + .8f * (position / 2)), .33f);
                        Vector2 floor = spot;
                        if (listener.Movement == null || Map.instance == null ||
                            !Map.instance.getVerticalLineIntersection(spot, ref floor) || Mathf.Abs(floor.y - piano.y) >= .55f ||
                            npc.moveTo(floor + new Vector2(0, .025f), listener.Route) < 0)
                        {
                            RemoveListener(_audience.Count - 1, "寻路失败", false);
                            continue;
                        }
                    }
                    Debug.Log("[ZSF] [围观] 邀请 NPC " + npc.cId + (family ? " · 家人" : ""));
                }
            }
        }

        private static bool NearPiano(Npc npc, Vector2 piano)
        {
            Vector2 offset = Feet(npc) - piano;
            return Mathf.Abs(offset.y) < .9f && offset.sqrMagnitude <= 2.9f * 2.9f;
        }

        private void ObserveAudience(float now)
        {
            if (now < _nextAudienceCheck) return;
            _nextAudienceCheck = now + .24f;
            if (_invited.Count < 4 && now - _canonStarted < 6f) InviteAudience(now);
            Vector2 piano = PianoPosition(_piano);
            for (int i = _audience.Count - 1; i >= 0; i--)
            {
                Listener listener = _audience[i];
                Npc npc = listener.Npc;
                if (npc == null || npc.locatedScene != _scene || !npc.isActiveAndEnabled)
                {
                    RemoveListener(i, "离开场景", false);
                    continue;
                }
                int status = listener.Token > 0 ? _audienceStatus(npc, listener.Token) : npc.checkOnHardDutyWork() ? 2 : 1;
                if (status != 1 || npc.onChat || npc.chatTarget != null)
                {
                    RemoveListener(i, status == 2 ? "硬日程接管" : "其他会话接管", false);
                    continue;
                }
                if (listener.Arrived)
                {
                    if (now >= listener.StayUntil) RemoveListener(i, "驻足到期", true);
                    else if (!NearPiano(npc, piano)) RemoveListener(i, "离开站位", false);
                    continue;
                }
                if (!NearPiano(npc, piano))
                {
                    if (now >= listener.ArriveBy) RemoveListener(i, "未按时到达", false);
                    continue;
                }
                listener.StopOwnWalk();
                listener.Arrived = true;
                listener.ArrivedAt = now;
                listener.StayUntil = now + 20f;
                if (npc.roleAnim != null) npc.roleAnim.setFlip(npc.transform.position.x > piano.x);
                if (npc.thinker != null) npc.think(MusicIcon(), 3.8f);
                npc.say("这段好听，我站这儿听一会儿。", 5);
                Debug.Log("[ZSF] [围观] 到达 NPC " + npc.cId + " · 驻足 20 秒");
            }
        }

        private void RemoveListener(int index, string reason, bool applause)
        {
            Listener listener = _audience[index];
            _audience.RemoveAt(index);
            Npc npc = listener.Npc;
            bool stillListening = npc != null && (listener.Token <= 0 || _audienceStatus(npc, listener.Token) == 1);
            listener.StopOwnWalk();
            if (listener.Token > 0) _releaseAudience(npc, listener.Token);
            if (npc == null) return;
            Thinker thinker = npc.thinker;
            if (_noteIcon != null && thinker != null && thinker.thinkImage != null && thinker.thinkImage.sprite == _noteIcon)
            {
                thinker.closeThinkBox();
                if (thinker.targetThinkBox != null && thinker.targetThinkBox.activeSelf) thinker.bkgBox.SetActive(true);
            }
            if (applause && stillListening && listener.Arrived && npc.isActiveAndEnabled && npc.locatedScene == _scene && CanListen(npc))
                npc.say("好听！下次还来听你弹。", 5);
            string stayed = listener.Arrived ? (Time.unscaledTime - listener.ArrivedAt).ToString("0.0", CultureInfo.InvariantCulture) : "0";
            Debug.Log("[ZSF] [围观] 释放 NPC " + npc.cId + " · " + reason + " · 停留 " + stayed + " 秒");
        }

        private void ReleaseAudience(string reason, bool applause)
        {
            for (int i = _audience.Count - 1; i >= 0; i--) RemoveListener(i, reason, applause);
            _invited.Clear();
        }

        private void FinishCanon()
        {
            _isCanon = false;
            _player.Info.FeelingValue.addValue(4);
            int count = 0;
            foreach (Npc npc in _scene.currentNpcSet)
            {
                if (npc == null || npc.locatedScene != _scene || !npc.isActiveAndEnabled) continue;
                npc.Info.FeelingValue.addValue(4);
                _player.Info.Interpersonal.addFavorValue(npc, .04f, true, false);
                count++;
            }
            _status = "这首曲子……怎么感觉整个世界都在跟着循环？";
            _player.say(_status, 8);
            ReleaseAudience("曲终", true);
            Debug.Log("[ZSF] Canon settled · scene actors=" + count);
        }

        private static readonly string[] PitchNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        private static readonly string[] Degrees = { "1", "#1", "2", "#2", "3", "4", "#4", "5", "#5", "6", "#6", "7" };
        private static readonly string[] OctaveLabels = { "C3–B3", "C4–B4", "C5–B5" };
        private static readonly Color Paper = new Color(.976f, .965f, .927f);
        private static readonly Color Ginger = new Color(.963f, .774f, .195f);
        private static readonly Color BlackKey = new Color(.112f, .105f, .093f);
        private static readonly Color Disabled = new Color(.883f, .869f, .822f);
        private static readonly Color EdgeLight = new Color(.87f, .84f, .76f);
        private GUIStyle _frame, _title, _center, _left, _small, _noteDark, _noteLight, _soft;
        private Texture2D _frameArt;
        private float _fontUnit, _unit;
        private int _keyStart, _keyCount;
        private Rect _statusArea, _libraryCaption;

        private void Layout()
        {
            float u = _unit = Mathf.Clamp(Screen.height / 1080f, .34f, 1.42f);
            Rect safe = Screen.safeArea;
            float width = Mathf.Min(1450f * u, safe.width * .89f);
            float bottom = Screen.height - safe.yMin - LowerStageMargin * u;
            bool list = _showLibrary && _score == null;
            float height = (list ? 625f : 364f) * u;
            _pad = new Rect(safe.center.x - width * .5f, bottom - height, width, height);
            float x = _pad.x + 15f * u, y = _pad.y + 12f * u, gap = 9f * u;
            float right = _pad.xMax - 15f * u, inner = right - x, line = 48f * u;
            _choiceCount = 0;
            float close = 106f * u, mode = 146f * u;
            Rect exit = new Rect(right - close, y, close, line);
            float modes = exit.x - mode * 2 - gap * 2;
            Put(new Rect(modes, y, mode, line), Operation.Free, "自由弹奏", selected: !_showLibrary);
            Put(new Rect(modes + mode + gap, y, mode, line), Operation.Library, "曲库", selected: _showLibrary);
            Put(exit, Operation.Close, "关闭");
            y += line + gap;
            _statusArea = new Rect(x + inner * .34f, y, inner * .66f, 44f * u);
            _libraryCaption = default(Rect);

            if (list)
            {
                _libraryCaption = new Rect(x + 4f * u, y, inner * .33f - gap, 44f * u);
                y += 46f * u;
                int first = _page * PageSize;
                for (int i = first; i < Math.Min(first + PageSize, _songs.Count); i++)
                {
                    PianoScore song = _songs[i];
                    Put(new Rect(x, y, inner, 47f * u), Operation.Song, song.Title, CanPlay(song), index: i);
                    y += 52f * u;
                }
                y = _pad.y + 315f * u;
                float nav = 113f * u;
                Put(new Rect(x, y, nav, line), Operation.Previous, "上一页", _page > 0);
                Put(new Rect(x + nav + gap, y, nav, line), Operation.Next, "下一页", _page < LastPage);
                Put(new Rect(right - 143f * u, y, 143f * u, line), Operation.Reload, "重扫曲谱", !_scanning);
            }
            else if (_score != null)
            {
                Put(new Rect(right - 139f * u, y, 139f * u, line), Operation.Stop, "停止");
                _statusArea = new Rect(x + 8f * u, y, inner - 165f * u, 44f * u);
            }
            else
            {
                float button = 92f * u;
                Put(new Rect(x, y, button, line), Operation.Lower, "低八度", _octave > 0);
                Put(new Rect(x + 214f * u, y, button, line), Operation.Higher, "高八度", _octave < 2);
            }

            float keyHeight = 223f * u;
            _keyboard = new Rect(x, bottom - keyHeight - 13f * u, inner, keyHeight);
            _keyStart = _showLibrary ? 0 : _octave * 12;
            _keyCount = _showLibrary ? 36 : 12;
            float white = inner / (_showLibrary ? 21 : 7);
            int column = 0;
            for (int index = _keyStart; index < _keyStart + _keyCount; index++)
            {
                if (IsBlack(index))
                    _keys[index] = new Rect(x + column * white - white * .30f, _keyboard.y, white * .60f, keyHeight * .60f);
                else
                {
                    _keys[index] = new Rect(x + column * white, _keyboard.y, white, keyHeight);
                    column++;
                }
            }
        }

        private static bool IsBlack(int index)
        {
            int pitch = index % 12;
            return pitch == 1 || pitch == 3 || pitch == 6 || pitch == 8 || pitch == 10;
        }

        private int KeyAt(Vector2 point)
        {
            if (!_keyboard.Contains(point)) return -1;
            for (int index = _keyStart; index < _keyStart + _keyCount; index++)
                if (IsBlack(index) && _keys[index].Contains(point)) return PianoNote.First + index;
            for (int index = _keyStart; index < _keyStart + _keyCount; index++)
                if (!IsBlack(index) && _keys[index].Contains(point)) return PianoNote.First + index;
            return -1;
        }

        private void Put(Rect area, Operation op, string text, bool enabled = true, bool selected = false, int index = 0)
        {
            _choices[_choiceCount++] = new Choice { Area = area, Operation = op, Text = text, Enabled = enabled, Highlight = selected, Index = index };
        }

        private Choice ChoiceAt(Vector2 point)
        {
            for (int i = 0; i < _choiceCount; i++) if (_choices[i].Area.Contains(point)) return _choices[i];
            return default(Choice);
        }

        private void OnGUI()
        {
            if (!_open || Event.current.type != EventType.Repaint) return;
            PrepareStyles();
            float u = _unit, left = _pad.x + 15f * u, top = _pad.y + 12f * u;
            Ink(new Rect(_pad.x + 6f * u, _pad.y + 7f * u, _pad.width, _pad.height), new Color(0, 0, 0, .27f));
            Frame(_pad, Paper);
            Rect title = new Rect(left, top, 123f * u, 48f * u);
            Frame(title, Ginger);
            GUI.Label(title, "钢琴", _title);
            Rect skill = new Rect(title.xMax + 13f * u, top, Mathf.Max(2f, _choices[0].Area.xMin - title.xMax - 20f * u), title.height);
            GUI.Label(skill, _skillLabel, _left);
            for (int i = 0; i < _choiceCount; i++) DrawChoice(_choices[i]);
            string status = _synth.Error ?? (_voiceCount < PianoNote.Count ? _warming ?? "正在准备钢琴音色…" : _status);
            if (_showLibrary && _score == null)
            {
                GUI.Label(_libraryCaption, "按音乐星级选曲", _left);
                status = status ?? _importStatus;
                Rect importInfo = new Rect(left + 252f * u, _pad.y + 316f * u, _pad.width - 417f * u, 48f * u);
                GUI.Label(importInfo, _importStatus, _small);
            }
            else if (!_showLibrary)
            {
                GUI.Label(new Rect(left + 98f * u, top + 57f * u, 109f * u, 48f * u), OctaveLabels[_octave], _center);
                if (status == null) status = "按下琴键弹奏，可多指合奏。";
            }
            GUI.Label(_statusArea, status, _soft);
            for (int i = _keyStart; i < _keyStart + _keyCount; i++)
                if (!IsBlack(i)) DrawKey(i, false);
            for (int i = _keyStart; i < _keyStart + _keyCount; i++)
                if (IsBlack(i)) DrawKey(i, true);
        }

        private void DrawChoice(Choice choice)
        {
            Color fill = !choice.Enabled ? Disabled : choice.Highlight ? Ginger : Color.white;
            Frame(choice.Area, fill);
            if (choice.Operation == Operation.Song)
            {
                Rect text = new Rect(choice.Area.x + 14f * _unit, choice.Area.y, choice.Area.width - 125f * _unit, choice.Area.height);
                GUI.Label(text, choice.Text, choice.Enabled ? _left : _soft);
                Rect tier = new Rect(choice.Area.xMax - 111f * _unit, choice.Area.y, 98f * _unit, choice.Area.height);
                GUI.Label(tier, _songs[choice.Index].TierText, choice.Enabled ? _center : _soft);
            }
            else GUI.Label(choice.Area, choice.Text, _center);
        }

        private void DrawKey(int index, bool black)
        {
            Rect bounds = _keys[index];
            if (_lit[index]) { bounds.y += 4f * _unit; bounds.height -= 4f * _unit; }
            Color fill = _lit[index] ? Ginger : black ? BlackKey : Color.white;
            Frame(bounds, fill);
            Rect shading = new Rect(bounds.x + 5f * _unit, bounds.yMax - 7f * _unit, bounds.width - 10f * _unit, 2f * _unit);
            Ink(shading, black && !_lit[index] ? new Color(.45f, .42f, .37f) : EdgeLight);
            GUIStyle style = black && !_lit[index] ? _noteLight : _noteDark;
            float height = 22f * _unit;
            GUI.Label(new Rect(bounds.x, bounds.yMax - height * 2 - 10f * _unit, bounds.width, height), _noteNames[index], style);
            GUI.Label(new Rect(bounds.x, bounds.yMax - height - 7f * _unit, bounds.width, height), Degrees[index % 12], style);
        }

        private void Frame(Rect rect, Color color)
        {
            Color previous = GUI.backgroundColor;
            GUI.backgroundColor = color;
            _frame.Draw(rect, GUIContent.none, false, false, false, false);
            GUI.backgroundColor = previous;
        }

        private static void Ink(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void PrepareStyles()
        {
            if (_frame == null)
            {
                const int size = 32;
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float a = Mathf.Abs(x + .5f - size * .5f) - (size * .5f - 8f);
                        float b = Mathf.Abs(y + .5f - size * .5f) - (size * .5f - 8f);
                        float distance = new Vector2(Mathf.Max(a, 0), Mathf.Max(b, 0)).magnitude + Mathf.Min(Mathf.Max(a, b), 0) -
                            7.45f + .24f * Mathf.Sin(x * .82f + y * .65f);
                        byte alpha = (byte)(Mathf.Clamp01(.5f - distance) * 255);
                        byte white = (byte)(Mathf.Clamp01(-2.8f - distance) * 255);
                        pixels[y * size + x] = new Color32(white, white, white, alpha);
                    }
                _frameArt = Texture("Piano ink", size, pixels);
                _frame = new GUIStyle { border = new RectOffset(10, 10, 10, 10) };
                _frame.normal.background = _frameArt;
                _center = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                _center.normal.textColor = Color.black;
                _title = new GUIStyle(_center);
                _left = new GUIStyle(_center) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
                _small = new GUIStyle(_left) { fontStyle = FontStyle.Normal, wordWrap = true };
                _soft = new GUIStyle(_left) { fontStyle = FontStyle.Normal };
                _soft.normal.textColor = new Color(.28f, .25f, .20f);
                _noteDark = new GUIStyle(_center) { clipping = TextClipping.Clip };
                _noteLight = new GUIStyle(_noteDark);
                _noteLight.normal.textColor = Color.white;
            }
            if (_unit == _fontUnit) return;
            _fontUnit = _unit;
            _title.fontSize = Mathf.RoundToInt(29 * _unit);
            _center.fontSize = Mathf.RoundToInt(23 * _unit);
            _left.fontSize = Mathf.RoundToInt(24 * _unit);
            _soft.fontSize = Mathf.RoundToInt(21 * _unit);
            _small.fontSize = Mathf.RoundToInt(18 * _unit);
            _noteDark.fontSize = _noteLight.fontSize = Mathf.RoundToInt(18 * _unit);
        }

        private Sprite MusicIcon()
        {
            if (_noteIcon != null) return _noteIcon;
            const int size = 52;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - 19f) / 11.5f, dy = (y - 12f - (x - 19f) * .21f) / 7f;
                    bool head = dx * dx + dy * dy <= 1f;
                    bool stem = x >= 26 && x <= 30 && y >= 14 && y <= 44;
                    bool flag = x >= 29 && x <= 44 && Mathf.Abs(y - (43f - (x - 29f) * .52f)) < 2.7f;
                    if (head || stem || flag) pixels[y * size + x] = new Color32(24, 20, 15, 255);
                }
            _noteTexture = Texture("Piano music note", size, pixels);
            _noteIcon = Sprite.Create(_noteTexture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
            return _noteIcon;
        }

        private static Texture2D Texture(string name, int size, Color32[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = name;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) ClosePiano();
        }

        private void OnDisable()
        {
            ClosePiano();
            ReleaseMenu();
            _fingers.Clear();
        }

        private void OnDestroy()
        {
            if (_synth != null) _synth.Dispose();
            if (_noteIcon != null) Destroy(_noteIcon);
            if (_noteTexture != null) Destroy(_noteTexture);
            if (_frameArt != null) Destroy(_frameArt);
        }
    }

    public sealed class FurnitureRaycaster : BaseRaycaster
    {
        internal FurnitureModHost Host;
        public override Camera eventCamera { get { return null; } }
        public override int sortOrderPriority { get { return int.MaxValue; } }
        public override int renderOrderPriority { get { return int.MaxValue; } }

        public override void Raycast(PointerEventData pointer, List<RaycastResult> results)
        {
            if (Host == null || !Host.isActiveAndEnabled || !Host.Captures(pointer.pointerId, pointer.position)) return;
            results.Add(new RaycastResult
            {
                gameObject = gameObject, module = this, distance = 0, screenPosition = pointer.position, index = results.Count
            });
        }
    }

    internal sealed class ProceduralPianoSynth
    {
        private const int Rate = 24000, Polyphony = 24;
        private const double ReleaseTime = .17;
        private readonly AudioClip[] _clips = new AudioClip[PianoNote.Count];
        private readonly Voice[] _voices = new Voice[Polyphony];
        private readonly ConcurrentQueue<Wave> _prepared = new ConcurrentQueue<Wave>();
        private readonly GameObject _owner;
        private volatile bool _disposed;
        private int _serial;
        internal int ReadyCount { get; private set; }
        internal volatile string Error;

        private struct Wave
        {
            internal int Key;
            internal float[] Samples;
        }

        private sealed class Voice
        {
            internal AudioSource Source;
            internal int Token, Key;
            internal double Start, Release, End;
            internal float Gain;
        }

        internal ProceduralPianoSynth(GameObject owner)
        {
            _owner = owner;
            var worker = new Thread(Prepare) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal };
            worker.Start();
        }

        private void Prepare()
        {
            try
            {
                for (int i = 0; i < _clips.Length && !_disposed; i++)
                {
                    int key = PianoNote.First + i;
                    _prepared.Enqueue(new Wave { Key = key, Samples = BuildSample(key) });
                }
            }
            catch (Exception e) { Error = "无法准备钢琴音色 · " + e.GetType().Name; }
        }

        private struct Partial
        {
            internal double Sin, Cos, RotateSin, RotateCos, Gain, Decay;

            internal Partial(double frequency, double gain, double falloff)
            {
                double angle = 2 * Math.PI * frequency / Rate;
                Sin = 0;
                Cos = 1;
                RotateSin = Math.Sin(angle);
                RotateCos = Math.Cos(angle);
                Gain = gain;
                Decay = Math.Exp(-falloff / Rate);
            }

            internal double Next()
            {
                double next = Sin * RotateCos + Cos * RotateSin;
                Cos = Cos * RotateCos - Sin * RotateSin;
                Sin = next;
                double value = Gain * Sin;
                Gain *= Decay;
                return value;
            }
        }

        internal static float[] BuildSample(int key)
        {
            double fundamental = 440 * Math.Pow(2, (key - 69) / 12.0);
            double height = (key - PianoNote.First) / 35.0;
            var data = new float[(int)(Rate * (2.60 - height * .93))];
            var partials = new Partial[8];
            partials[0] = new Partial(fundamental * .9994, .48, 1.55 + .78 * height);
            partials[1] = new Partial(fundamental * 1.0019, .27, 1.72 + .9 * height);
            for (int i = 1; i <= 6; i++)
            {
                int harmonic = i + 1;
                double frequency = fundamental * harmonic * (1 + .00058 * (harmonic * harmonic - 1));
                partials[i + 1] = new Partial(frequency, .66 / (harmonic * harmonic), 2.3 + i * 2.6 + 1.4 * height);
            }
            uint noiseSeed = (uint)(key * 8713);
            double hammer = .055, hammerDecay = Math.Exp(-82.0 / Rate), previousNoise = 0;
            int fade = Rate / 9;
            for (int i = 0; i < data.Length; i++)
            {
                double value = 0;
                for (int j = 0; j < partials.Length; j++) value += partials[j].Next();
                noiseSeed = unchecked(noiseSeed * 1664525U + 1013904223U);
                double noise = (noiseSeed >> 16) / 32768.0 - 1;
                value += (noise - .70 * previousNoise) * hammer;
                previousNoise = noise;
                hammer *= hammerDecay;
                double edge = Math.Min(1, Math.Min(i / (Rate * .0035), (data.Length - i - 1) / (double)fade));
                data[i] = (float)(value * edge * .83);
            }
            return data;
        }

        internal void UploadOne()
        {
            Wave wave;
            if (ReadyCount == PianoNote.Count || !_prepared.TryDequeue(out wave)) return;
            int index = wave.Key - PianoNote.First;
            AudioClip clip = AudioClip.Create("ZSF Piano " + wave.Key, wave.Samples.Length, 1, Rate, false);
            if (!clip.SetData(wave.Samples, 0))
            {
                UnityEngine.Object.Destroy(clip);
                Error = "钢琴音色上传失败";
                return;
            }
            _clips[index] = clip;
            ReadyCount++;
        }

        internal int Play(int key, float gain, double now, double start, double duration)
        {
            AudioClip clip = _clips[key - PianoNote.First];
            if (clip == null) return 0;
            int slot = 0;
            for (int i = 0; i < _voices.Length; i++)
            {
                Voice candidate = _voices[i];
                if (candidate == null || candidate.Token == 0 || candidate.End <= now) { slot = i; break; }
                if (candidate.End < _voices[slot].End) slot = i;
            }
            Voice voice = _voices[slot];
            if (voice == null)
            {
                var source = _owner.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0;
                source.dopplerLevel = 0;
                source.priority = 96;
                voice = _voices[slot] = new Voice { Source = source };
            }
            else voice.Source.Stop();
            voice.Token = ++_serial;
            voice.Key = key;
            voice.Start = start;
            voice.Release = duration > 0 ? start + duration : double.PositiveInfinity;
            voice.End = Math.Min(start + clip.length, voice.Release + ReleaseTime);
            voice.Gain = Mathf.Clamp01(gain) * .34f;
            voice.Source.clip = clip;
            voice.Source.volume = voice.Gain;
            if (start <= now) voice.Source.Play();
            else voice.Source.PlayScheduled(start);
            return voice.Token;
        }

        internal void Release(int token, double now)
        {
            if (token == 0) return;
            foreach (Voice voice in _voices)
            {
                if (voice == null || voice.Token != token) continue;
                voice.Release = Math.Min(voice.Release, now);
                voice.End = Math.Min(voice.End, now + ReleaseTime);
                return;
            }
        }

        internal void Tick(double now, bool[] lit)
        {
            Array.Clear(lit, 0, lit.Length);
            foreach (Voice voice in _voices)
            {
                if (voice == null || voice.Token == 0 || now < voice.Start) continue;
                if (now >= voice.End)
                {
                    voice.Source.Stop();
                    voice.Token = 0;
                }
                else if (now >= voice.Release)
                {
                    float release = Mathf.Clamp01((float)((voice.Release + ReleaseTime - now) / ReleaseTime));
                    voice.Source.volume = voice.Gain * release * release;
                }
                else lit[voice.Key - PianoNote.First] = true;
            }
        }

        internal void Stop()
        {
            foreach (Voice voice in _voices)
            {
                if (voice == null || voice.Token == 0) continue;
                voice.Source.Stop();
                voice.Token = 0;
            }
        }

        internal void Dispose()
        {
            _disposed = true;
            Stop();
            foreach (AudioClip clip in _clips)
                if (clip != null) UnityEngine.Object.Destroy(clip);
        }
    }

    internal sealed class CanonNotes
    {
        private static readonly int[] Melody = { 6, 4, 2, 1, 11, 9, 11, 1 };
        private static readonly int[] Bass = { 2, 9, 11, 6, 7, 2, 7, 9 };
        private readonly int[] _keys = new int[8];
        private int _count;
        private double _last;

        internal bool Add(int key, double now)
        {
            if (now - _last > 2.8) _count = 0;
            _last = now;
            if (_count == 8) { Array.Copy(_keys, 1, _keys, 0, 7); _count = 7; }
            _keys[_count++] = key % 12;
            if (_count != 8 || (!Matches(Melody) && !Matches(Bass))) return false;
            _count = 0;
            return true;
        }

        internal void Reset() { _count = 0; }

        private bool Matches(int[] pattern)
        {
            for (int i = 0; i < _keys.Length; i++) if (_keys[i] != pattern[i]) return false;
            return true;
        }
    }

    internal struct PianoNote
    {
        internal const int First = 48, Last = 83, Count = Last - First + 1;
        internal readonly int Key;
        internal readonly double Start, Duration;
        internal readonly float Gain;

        internal PianoNote(int key, double start, double duration, float gain)
        {
            // Keep the pitch class of notes outside the playable three octaves.
            if (key < First) key = First + ((key - First) % 12 + 12) % 12;
            if (key > Last) key = Last - ((Last - key) % 12 + 12) % 12;
            Key = key;
            Start = start;
            Duration = Math.Max(.055, duration);
            Gain = gain;
        }

        internal static int ByTime(PianoNote left, PianoNote right)
        {
            int start = left.Start.CompareTo(right.Start);
            return start == 0 ? left.Key.CompareTo(right.Key) : start;
        }
    }

    internal sealed class PianoScore
    {
        internal const int MaxNotes = 32000;
        internal const double MaxSeconds = 1200;
        internal readonly string Title, Origin, TierText;
        internal readonly int Tier;
        internal readonly bool Canon;
        internal readonly PianoNote[] Notes;
        internal readonly double Duration;

        internal PianoScore(string title, string origin, int tier, List<PianoNote> notes, bool canon = false)
        {
            if (notes.Count == 0 || notes.Count > MaxNotes) throw new FormatException("音符数量超出范围");
            notes.Sort(PianoNote.ByTime);
            foreach (PianoNote note in notes) Duration = Math.Max(Duration, note.Start + note.Duration);
            if (Duration > MaxSeconds) throw new FormatException("曲谱超过 20 分钟");
            Title = title;
            Origin = origin;
            Tier = tier;
            TierText = tier == 1 ? "0–1 ★" : tier.ToString(CultureInfo.InvariantCulture) + " ★";
            Notes = notes.ToArray();
            Canon = canon;
        }
    }

    internal static class PianoCatalog
    {
        // Short arrangements of public-domain themes. The left-hand voicings are built here.
        internal static List<PianoScore> BuiltIn()
        {
            return new List<PianoScore>
            {
                Song("两只老虎", 1, 112,
                    "C4 D4 E4 C4 C4 D4 E4 C4 E4 F4 G4:2 E4 F4 G4:2 G4:.5 A4:.5 G4:.5 F4:.5 E4 C4 G4:.5 A4:.5 G4:.5 F4:.5 E4 C4 C4 G3 C4:2 C4 G3 C4:2",
                    "C3+G3:4 C3+G3:4 C3+E3:2 G3+B3:2 C3+E3:2 G3+B3:2 F3+A3:2 C3+G3:2 F3+A3:2 C3+G3:2 C3+E3:2 C3+G3:2 C3+E3:2 C3+G3:2"),
                Song("小星星", 1, 96,
                    "C4 C4 G4 G4 A4 A4 G4:2 F4 F4 E4 E4 D4 D4 C4:2 G4 G4 F4 F4 E4 E4 D4:2 G4 G4 F4 F4 E4 E4 D4:2 C4 C4 G4 G4 A4 A4 G4:2 F4 F4 E4 E4 D4 D4 C4:2",
                    "C3+G3:4 F3+A3:2 C3+G3:2 F3+A3:2 C3+G3:2 G3+B3:2 C3+E3:2 C3+G3:2 F3+A3:2 C3+E3:2 G3+B3:2 C3+G3:2 F3+A3:2 C3+E3:2 G3+B3:2 C3+G3:4 F3+A3:2 C3+G3:2 F3+A3:2 C3+G3:2 G3+B3:2 C3+E3:2"),
                Song("欢乐颂 · 贝多芬", 2, 104,
                    "E4 E4 F4 G4 G4 F4 E4 D4 C4 C4 D4 E4 E4:1.5 D4:.5 D4:2 E4 E4 F4 G4 G4 F4 E4 D4 C4 C4 D4 E4 D4:1.5 C4:.5 C4:2",
                    "C3 G3 C4+E4 G3 C3 G3 G3+B3 G3 A3 E4 F3+A3 F3 C3+G3:2 G3+D4:2 C3 G3 C4+E4 G3 C3 G3 G3+B3 G3 A3 E4 F3+A3 F3 G3+B3:2 C3+E3+G3:2"),
                Song("绿袖子 · 英格兰民谣", 2, 94,
                    "A4 C5:2 D5 E5:1.5 F5:.5 E5 D5:2 B4 G4:1.5 A4:.5 B4 C5:2 A4 A4:1.5 G#4:.5 A4 B4:2 G#4 E4:2 A4 C5:2 D5 E5:1.5 F5:.5 E5 D5:2 B4 G4:1.5 A4:.5 B4 C5:1.5 B4:.5 A4 G#4:1.5 F#4:.5 G#4 A4:3",
                    "A3+E4:3 C3+G3:3 G3+D4:3 G3+B3:3 A3+C4:3 E3+G#3:3 E3+B3:3 A3+E4:3 C3+G3:3 G3+D4:3 G3+B3:3 F3+A3:3 E3+G#3:3 A3+C4+E4:3"),
                Song("卡农（原版致敬版） · 帕赫贝尔", 3, 76,
                    "F#5:2 E5:2 D5:2 C#5:2 B4:2 A4:2 B4:2 C#5:2 D5 F#5 A5 G5 F#5 D5 E5 C#5 D5 B4 D5 A4 B4 G4 A4 C#5 D5:2",
                    "D3+F#3+A3:2 A3+C#4+E4:2 B3+D4+F#4:2 F#3+A3+C#4:2 G3+B3+D4:2 D3+F#3+A3:2 G3+B3+D4:2 A3+C#4+E4:2 D3 A3 A3 E4 B3 F#4 F#3 C#4 G3 D4 D3 A3 G3 D4 A3 E4 D3+F#3+A3:2", true),
                Song("G 大调小步舞曲 · 佩措尔德", 3, 109,
                    "D5 G4:.5 A4:.5 B4:.5 C5:.5 D5 G4 G4 E5 C5:.5 D5:.5 E5:.5 F#5:.5 G5 G4 G4 C5 D5:.5 C5:.5 B4:.5 A4:.5 B4 C5:.5 B4:.5 A4:.5 G4:.5 F#4 G4:.5 A4:.5 B4:.5 G4:.5 A4:3",
                    "G3 B3 G3 B3 D4 G3 C4 E4 C4 B3 D4 G3 A3 C4 D4 G3 B3 G3 D3 F#3 D4 D3+F#3+A3:3"),
                Song("致爱丽丝 · 贝多芬", 4, 98,
                    "E5:.5 D#5:.5 E5:.5 D#5:.5 E5:.5 B4:.5 D5:.5 C5:.5 A4:1.5 C4:.5 E4:.5 A4:.5 B4:1.5 E4:.5 G#4:.5 B4:.5 C5:1.5 E4:.5 E5:.5 D#5:.5 E5:.5 D#5:.5 E5:.5 B4:.5 D5:.5 C5:.5 A4:1.5 C4:.5 E4:.5 A4:.5 B4:1.5 E4:.5 C5:.5 B4:.5 A4:2",
                    "0:4 A3:.5 E4:.5 C5:.5 0:1.5 E3:.5 E4:.5 G#4:.5 0:1.5 A3:.5 E4:.5 A4:.5 0:5 A3:.5 E4:.5 C5:.5 0:1.5 E3:.5 E4:.5 G#4:.5 0:1.5 A3+C4+E4:2"),
                Song("土耳其进行曲 · 莫扎特", 4, 118,
                    "B4:.25 A4:.25 G#4:.25 A4:.25 C5:.5 0:.5 D5:.25 C5:.25 B4:.25 C5:.25 E5:.5 0:.5 F5:.25 E5:.25 D#5:.25 E5:.25 B5:.25 A5:.25 G#5:.25 A5:.25 B5:.25 A5:.25 G#5:.25 A5:.25 C5:1 A5 G#5:.5 F#5:.5 E5:.5 D5:.5 C5:.5 B4:.5 A4:2",
                    "A3 E4+A4 A3 E4+A4 E3 G#3+B3 E3 G#3+B3 A3+C4 E3+G#3 F3+A3 E3+B3 A3+C4+E4:2"),
                Song("降 E 大调夜曲 · 肖邦", 5, 96,
                    "Bb4:.5 G5:2 F5:.5 G5:.5 F5:.5 Eb5:1.5 Bb4:.5 G5:.75 F5:.25 G5:.5 F5:.5 Eb5:1.5 C5:.5 C5:.5 Bb4:.5 Bb4:.5 Ab4:.5 Bb4:1.5 G4:.5 Bb4:.5 Eb5:.5 F5:.5 G5:.5 F5:.5 Eb5:2",
                    "0:.5 Eb3:.5 G3+Bb3+Eb4:1 Bb3:.5 Ab3+Bb3+D4:1 Eb3:.5 G3+Bb3+Eb4:1 Bb3:.5 Ab3+Bb3+D4:1 Eb3:.5 G3+Bb3+Eb4:1 Ab3:.5 Ab3+C4+Eb4:1 Bb3:.5 Ab3+Bb3+D4:1 Eb3:.5 G3+Bb3+Eb4:1 Bb3:.5 Ab3+Bb3+D4:1 Eb3+G3+Bb3:2"),
                Song("天鹅湖 · 柴可夫斯基", 5, 72,
                    "F#4:2 B4:.75 C#5:.25 D5:.75 E5:.25 F#5:2 D5:.75 F#5:.25 E5:2 C#5:.75 E5:.25 D5:2 B4:.75 D5:.25 C#5:2 A#4:.75 C#5:.25 B4:3",
                    "0:2 B3:.5 F#4:.5 B4:.5 D5:.5 B3:.5 F#4:.5 D4:.5 F#4:.5 G3:.5 D4:.5 G4:.5 B4:.5 A3:.5 E4:.5 A4:.5 C#5:.5 F#3:.5 C#4:.5 F#4:.5 A#4:.5 B3+D4+F#4:3"),
                Song("月光 · 德彪西", 6, 62,
                    "F5+Ab5:1.5 Eb5+G5:.75 Db5+F5:.75 Eb5+G5:1.5 Db5+F5:.75 Ab4+Db5:.75 Bb4+Gb5:1.5 Ab4+F5:.75 Gb4+Eb5:.75 F4+Db5:2.25 Ab4+F5:.75 Db5+Ab5:1.5 C5+Gb5:.75 Bb4+F5:.75 Ab4+Eb5:1.5 Gb4+Db5:.75 F4+Ab4+Db5:2.25",
                    "Db3 Ab3:.5 F4:.5 Ab3 Db3 Ab3:.5 Db4:.5 F4 Gb3 Db4:.5 Gb4:.5 Db4 Db3 Ab3:.75 Db4:.75 F4:.5 Ab3:.5 Db4:.5 F4:.5 Ab4:.5 F4:.5 Ab3 Eb4:.5 Gb4:.5 Eb4 Db3+F3+Ab3:2.25"),
                Song("小夜曲 · 舒伯特", 6, 94,
                    "A4:.5 A4:.5 D5 E5 F5:1.5 E5:.5 D5 C#5 D5:2 A4:.5 A4:.5 D5 E5 F5:1.5 G5:.5 A5 G5 F5 E5 D5:2 C#5:.5 E5:.5 A5:.75 G5:.25 F5:.75 E5:.25 D5:1.5 C#5:.5 D5:2",
                    "D3 A3:.5 F4:.5 A3 D3 A3:.5 F4:.5 A3 A3 E4:.5 G4:.5 C#4 D3 A3:.5 F4:.5 A3 D3 A3:.5 F4:.5 A3 G3 D4:.5 Bb4:.5 D4 A3 E4:.5 G4:.5 C#4 D3+F3+A3:2"),
                Song("月光奏鸣曲第三乐章 · 贝多芬", 7, 154,
                    "C#4:.25 G#4:.25 C#5:.25 E5:.25 G#4:.25 C#5:.25 E5:.25 G#5:.25 C#5:.25 E5:.25 G#5:.25 B5:.25 C#5+E5+A5:.5 C#5+E5+A5:.5 C#4:.25 G#4:.25 C#5:.25 E5:.25 G#4:.25 C#5:.25 E5:.25 G#5:.25 C#5:.25 E5:.25 G#5:.25 B5:.25 D#5+F#5+B5:.5 D#5+F#5+B5:.5 B4:.25 F#5:.25 B5:.25 F#5:.25 A4:.25 E5:.25 A5:.25 E5:.25 G#4:.25 D#5:.25 G#5:.25 D#5:.25 C#5+E5+G#5:1.5",
                    "C#3+G#3:.5 C#3:.5 E3:.5 G#3:.5 C#4:.5 E4:.5 A3+E4:.5 A3+E4:.5 C#3+G#3:.5 C#3:.5 E3:.5 G#3:.5 C#4:.5 E4:.5 B3+F#4:.5 B3+F#4:.5 B3 F#3 G#3 C#3+E3+G#3:1.5"),
                Song("钟 · 李斯特", 7, 138,
                    "D#5:.25 B5:.25 D#5:.25 B5:.25 D#5:.25 B5:.25 D#5:.5 B4:.25 B5:.25 A#4:.25 B5:.25 G#4:.25 B5:.25 D#5:.5 D#5:.25 B5:.25 E5:.25 B5:.25 F#5:.25 B5:.25 G#5:.5 F#5:.25 B5:.25 E5:.25 B5:.25 D#5:.25 B5:.25 C#5:.25 D#5:.25 B4:.25 D#5:.25 G#4:.25 B4:.25 D#5:.25 G#5:.25 B5:.5 G#4+B4+D#5+G#5:1.5",
                    "G#3:.5 B3+D#4:.5 G#3:.5 B3+D#4:.5 E3:.5 G#3+B3:.5 E3:.5 G#3+B3:.5 F#3:.5 A#3+C#4:.5 F#3:.5 A#3+C#4:.5 D#3:.5 G3+A#3:.5 D#3:.5 G3+A#3:.5 G#3:.25 D#4:.25 G#4:.25 D#4:.25 B3:.25 D#4:.25 B4:.5 G#3+B3+D#4:1.5")
            };
        }

        private static PianoScore Song(string title, int tier, int bpm, string melody, string bass, bool canon = false)
        {
            var notes = new List<PianoNote>();
            double seconds = 60.0 / bpm;
            double right = 0, left = 0;
            PianoText.AddTrack(melody, 60, 0, seconds, .82f, notes, ref right);
            PianoText.AddTrack(bass, 48, 0, seconds, .49f, notes, ref left);
            return new PianoScore(title, "经典主题 · 36 键原创编配", tier, notes, canon);
        }

        internal sealed class Import
        {
            internal readonly List<PianoScore> Songs = new List<PianoScore>();
            internal int Errors;
            internal string FirstError;
        }

        internal static Import Scan(string folder)
        {
            var result = new Import();
            try
            {
                Directory.CreateDirectory(folder);
                var paths = new List<string>();
                foreach (string path in Directory.EnumerateFiles(folder))
                {
                    string extension = Path.GetExtension(path);
                    if (extension.Equals(".txt", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".mid", StringComparison.OrdinalIgnoreCase)) paths.Add(path);
                }
                paths.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string path in paths)
                {
                    string title = Path.GetFileNameWithoutExtension(path);
                    try
                    {
                        bool text = Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase);
                        if (new FileInfo(path).Length > (text ? 256 * 1024 : 4 * 1024 * 1024))
                            throw new FormatException(text ? "文本超过 256 KB" : "MIDI 超过 4 MB");
                        if (text) result.Songs.Add(PianoText.Read(title, File.ReadAllLines(path)));
                        else result.Songs.AddRange(StandardMidi.Read(title, File.ReadAllBytes(path)));
                    }
                    catch (Exception e)
                    {
                        result.Errors++;
                        if (result.FirstError == null) result.FirstError = title + " · " + e.Message;
                    }
                }
            }
            catch (Exception e) { result.Errors++; result.FirstError = e.Message; }
            return result;
        }
    }

    internal static class PianoText
    {
        private static readonly int[] Scale = { 0, 2, 4, 5, 7, 9, 11 };
        private static readonly char[] Separators = { ' ', '\t', '|' };
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        internal static PianoScore Read(string fileName, string[] lines)
        {
            string title = fileName;
            int tier = 1, bpm = 100, key = 0;
            var melody = new List<string>();
            var bass = new List<string>();
            bool left = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0) line = line.Substring(0, comment);
                line = line.Trim();
                if (line.Length == 0) continue;
                int equals = line.IndexOf('=');
                if (equals >= 0)
                {
                    string label = line.Substring(0, equals).Trim().ToLowerInvariant();
                    string value = line.Substring(equals + 1).Trim();
                    switch (label)
                    {
                        case "title": case "曲名": if (value.Length != 0) title = value; break;
                        case "bpm": case "速度": bpm = ReadInt(value, 30, 320, "BPM"); break;
                        case "level": case "难度": tier = ReadInt(value, 1, 7, "难度"); break;
                        case "key": case "调": key = NamedPitch(value, false); break;
                        default: throw new FormatException("未知简谱字段 " + label);
                    }
                    continue;
                }
                if (line.StartsWith("L:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("左手:", StringComparison.Ordinal))
                {
                    left = true;
                    line = line.Substring(line.IndexOf(':') + 1);
                }
                if (line.StartsWith("R:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("右手:", StringComparison.Ordinal))
                {
                    left = false;
                    line = line.Substring(line.IndexOf(':') + 1);
                }
                (left ? bass : melody).Add(line);
            }
            var notes = new List<PianoNote>();
            double right = 0, low = 0, seconds = 60.0 / bpm;
            foreach (string line in melody) AddTrack(line, 60, key, seconds, .80f, notes, ref right);
            foreach (string line in bass) AddTrack(line, 48, key, seconds, .52f, notes, ref low);
            return new PianoScore(title, "ModMusic · 简谱", tier, notes);
        }

        private static int ReadInt(string value, int min, int max, string label)
        {
            int result;
            if (!int.TryParse(value, NumberStyles.Integer, Invariant, out result) || result < min || result > max)
                throw new FormatException(label + " 应在 " + min + "–" + max + " 之间");
            return result;
        }

        internal static void AddTrack(string line, int baseKey, int tonic, double beatSeconds, float gain,
            List<PianoNote> notes, ref double time)
        {
            foreach (string item in line.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = item.IndexOf(':');
                double beats = 1;
                if (colon >= 0 && (!double.TryParse(item.Substring(colon + 1), NumberStyles.AllowDecimalPoint, Invariant, out beats)
                    || beats < .03125 || beats > 32)) throw new FormatException("无效时值 " + item);
                double length = beats * beatSeconds;
                string chord = colon < 0 ? item : item.Substring(0, colon);
                if (chord != "0" && chord != "-")
                {
                    foreach (string name in chord.Split('+'))
                    {
                        if (notes.Count >= PianoScore.MaxNotes) throw new FormatException("音符太多");
                        notes.Add(new PianoNote(ReadPitch(name, baseKey + tonic), time, length * .87, gain));
                    }
                }
                time += length;
                if (time > PianoScore.MaxSeconds) throw new FormatException("曲谱超过 20 分钟");
            }
        }

        private static int ReadPitch(string name, int baseKey)
        {
            if (name.Length == 0) throw new FormatException("和弦中缺少音符");
            char head = name[0];
            if ((head >= 'A' && head <= 'G') || (head >= 'a' && head <= 'g' && head != 'b'))
                return NamedPitch(name, true);
            int at = 0, accidental = Accidental(head);
            if (accidental != 0) at++;
            if (at == name.Length || name[at] < '1' || name[at] > '7')
                throw new FormatException("无法识别音符 " + name);
            int result = baseKey + Scale[name[at++] - '1'] + accidental;
            while (at < name.Length)
            {
                char octave = name[at++];
                if (octave != '\'' && octave != ',') throw new FormatException("无效八度 " + name);
                result += octave == '\'' ? 12 : -12;
            }
            return result;
        }

        private static int NamedPitch(string name, bool octave)
        {
            if (name.Length == 0) throw new FormatException("缺少音名");
            int seed = "CDEFGAB".IndexOf(char.ToUpperInvariant(name[0]));
            if (seed < 0) throw new FormatException("无效音名 " + name);
            int at = 1, pitch = Scale[seed];
            if (at < name.Length && Accidental(name[at]) != 0) pitch += Accidental(name[at++]);
            if (octave)
                return pitch + 12 * (1 + ReadInt(name.Substring(at), 0, 9, "八度"));
            if (at != name.Length) throw new FormatException("调号应为 C、D、F# 等");
            return pitch;
        }

        private static int Accidental(char value)
        {
            return value == '#' || value == '♯' ? 1 : value == 'b' || value == '♭' ? -1 : 0;
        }
    }

    internal static class StandardMidi
    {
        private const int Header = 0x4d546864, Track = 0x4d54726b;
        private const int NoteOff = 0x80, NoteOn = 0x90, Control = 0xb0, Tempo = 0x51;
        private const int MaxEvents = 160000;

        private sealed class Reader
        {
            private readonly byte[] _data;
            private readonly int _end;
            private int _position;
            internal int Remaining { get { return _end - _position; } }

            internal Reader(byte[] data, int position, int length)
            {
                _data = data;
                _position = position;
                _end = position + length;
            }

            internal int Byte()
            {
                if (_position == _end) throw new FormatException("MIDI 数据不完整");
                return _data[_position++];
            }

            internal int DataByte()
            {
                int value = Byte();
                if (value >= 0x80) throw new FormatException("无效 MIDI 通道数据");
                return value;
            }

            internal int Word(int bytes)
            {
                int value = 0;
                for (int i = 0; i < bytes; i++) value = (value << 8) | Byte();
                return value;
            }

            internal int Variable()
            {
                int value = 0;
                for (int i = 0; i < 4; i++)
                {
                    int next = Byte();
                    value = (value << 7) | (next & 127);
                    if ((next & 128) == 0) return value;
                }
                throw new FormatException("无效 MIDI 变长整数");
            }

            internal void Skip(int length)
            {
                if (length < 0 || length > Remaining) throw new FormatException("MIDI 数据块越界");
                _position += length;
            }

            internal Reader Sub(int length)
            {
                int start = _position;
                Skip(length);
                return new Reader(_data, start, length);
            }
        }

        private struct Event
        {
            internal long Tick;
            internal int Order, Type, Channel, Key, Value;
        }

        private struct Held
        {
            internal int Key, Velocity;
            internal double Start;
        }

        internal static List<PianoScore> Read(string title, byte[] bytes)
        {
            var file = new Reader(bytes, 0, bytes.Length);
            if (file.Word(4) != Header) throw new FormatException("缺少 MThd");
            Reader header = file.Sub(file.Word(4));
            int format = header.Word(2), tracks = header.Word(2), division = header.Word(2);
            if (format > 2 || tracks < 1 || tracks > 128 || (format == 0 && tracks != 1) || division == 0)
                throw new FormatException("无效 MIDI 格式或时间分辨率");
            var songs = new List<PianoScore>();
            var events = new List<Event>();
            int found = 0, total = 0;
            while (found < tracks)
            {
                int kind = file.Word(4);
                Reader chunk = file.Sub(file.Word(4));
                if (kind != Track) continue;
                found++;
                ReadTrack(chunk, events, ref total);
                if (format != 2) continue;
                PianoScore pattern = MakeScore(title + " · " + found, division, events);
                if (pattern != null) songs.Add(pattern);
                events.Clear();
            }
            if (format != 2)
            {
                PianoScore score = MakeScore(title, division, events);
                if (score != null) songs.Add(score);
            }
            if (songs.Count == 0) throw new FormatException("MIDI 没有可弹奏的音符");
            return songs;
        }

        private static void ReadTrack(Reader track, List<Event> events, ref int total)
        {
            long tick = 0;
            int running = 0;
            while (track.Remaining > 0)
            {
                if (++total > MaxEvents) throw new FormatException("MIDI 事件过多");
                tick += track.Variable();
                int lead = track.Byte();
                if (lead == 0xff)
                {
                    running = 0;
                    int type = track.Byte(), length = track.Variable();
                    if (type == 0x2f)
                    {
                        track.Skip(length);
                        break;
                    }
                    if (type == Tempo && length == 3)
                    {
                        int value = track.Word(3);
                        if (value > 0) Add(events, tick, Tempo, 0, 0, value);
                    }
                    else track.Skip(length);
                    continue;
                }
                if (lead == 0xf0 || lead == 0xf7)
                {
                    running = 0;
                    track.Skip(track.Variable());
                    continue;
                }
                if (lead >= 0xf0 || (lead < 0x80 && running == 0))
                    throw new FormatException("无效 MIDI 状态字节");
                int first;
                if (lead >= 0x80) { running = lead; first = track.DataByte(); }
                else first = lead;
                int command = running & 0xf0, channel = running & 15;
                int second = command == 0xc0 || command == 0xd0 ? 0 : track.DataByte();
                if (channel == 9) continue;
                if (command == NoteOn || command == NoteOff ||
                    (command == Control && (first == 64 || first == 120 || first == 123)))
                    Add(events, tick, command, channel, first, second);
            }
            Add(events, tick, 0, 0, 0, 0);
        }

        private static void Add(List<Event> events, long tick, int type, int channel, int key, int value)
        {
            events.Add(new Event { Tick = tick, Order = events.Count, Type = type, Channel = channel, Key = key, Value = value });
        }

        private static int Compare(Event left, Event right)
        {
            int time = left.Tick.CompareTo(right.Tick);
            return time == 0 ? left.Order.CompareTo(right.Order) : time;
        }

        private static PianoScore MakeScore(string title, int division, List<Event> events)
        {
            double secondsPerTick = 0;
            if ((division & 0x8000) != 0)
            {
                int ticks = division & 255, frames = 256 - (division >> 8);
                if (ticks == 0 || (frames != 24 && frames != 25 && frames != 29 && frames != 30))
                    throw new FormatException("无效 SMPTE 分辨率");
                secondsPerTick = 1.0 / (ticks * (frames == 29 ? 30000.0 / 1001 : frames));
            }
            events.Sort(Compare);
            var active = new Queue<Held>[16 * 128];
            var pedalNotes = new List<Held>[16];
            var pedal = new bool[16];
            var notes = new List<PianoNote>();
            long previousTick = 0;
            int tempo = 500000;
            double now = 0;
            foreach (Event message in events)
            {
                now += (message.Tick - previousTick) * (secondsPerTick > 0 ? secondsPerTick : tempo / (1000000.0 * division));
                previousTick = message.Tick;
                if (now > PianoScore.MaxSeconds) throw new FormatException("曲谱超过 20 分钟");
                if (message.Type == Tempo) { tempo = message.Value; continue; }
                int channel = message.Channel, index = channel * 128 + message.Key;
                if (message.Type == NoteOn && message.Value > 0)
                {
                    if (active[index] == null) active[index] = new Queue<Held>(1);
                    active[index].Enqueue(new Held { Key = message.Key, Start = now, Velocity = message.Value });
                }
                else if (message.Type == NoteOff || message.Type == NoteOn)
                {
                    Queue<Held> key = active[index];
                    if (key == null || key.Count == 0) continue;
                    Held note = key.Dequeue();
                    if (pedal[channel])
                    {
                        if (pedalNotes[channel] == null) pedalNotes[channel] = new List<Held>();
                        pedalNotes[channel].Add(note);
                    }
                    else Finish(note, now, notes);
                }
                else if (message.Type == Control)
                {
                    if (message.Key == 64)
                    {
                        pedal[channel] = message.Value >= 64;
                        if (!pedal[channel]) FinishPedal(pedalNotes[channel], now, notes);
                    }
                    else
                    {
                        FinishPedal(pedalNotes[channel], now, notes);
                        for (int key = 0; key < 128; key++) FinishKey(active[channel * 128 + key], now, notes);
                        pedal[channel] = false;
                    }
                }
            }
            foreach (Queue<Held> key in active) FinishKey(key, now, notes);
            foreach (List<Held> held in pedalNotes) FinishPedal(held, now, notes);
            if (notes.Count == 0) return null;
            double density = notes.Count / Math.Max(.70, now);
            int tier = density < 5 ? 1 : density < 7 ? 2 : density < 9 ? 3 :
                density < 12 ? 4 : density < 16 ? 5 : density < 21 ? 6 : 7;
            return new PianoScore(title, "ModMusic · MIDI", tier, notes);
        }

        private static void Finish(Held held, double now, List<PianoNote> notes)
        {
            if (notes.Count >= PianoScore.MaxNotes) throw new FormatException("MIDI 音符过多");
            notes.Add(new PianoNote(held.Key, held.Start, now - held.Start, .16f + .80f * held.Velocity / 127));
        }

        private static void FinishKey(Queue<Held> held, double now, List<PianoNote> notes)
        {
            if (held == null) return;
            while (held.Count != 0) Finish(held.Dequeue(), now, notes);
        }

        private static void FinishPedal(List<Held> held, double now, List<PianoNote> notes)
        {
            if (held == null) return;
            foreach (Held note in held) Finish(note, now, notes);
            held.Clear();
        }
    }
}
