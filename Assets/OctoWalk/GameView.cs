using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
#endif
using static OctoWalk.Draw;

namespace OctoWalk
{
    // Menu, world and HUD. It only draws what the server says and sends the player's keys.
    public class GameView : MonoBehaviour
    {
        class Avatar
        {
            public RectTransform Root, Bird;
            public CanvasGroup Group;
            public Text Name;
            public bool Online;
            public int Points;
        }

        class Row
        {
            public GameObject Root;
            public Image Card, Colour, Dot;
            public Text Name, Info, Points;
        }

        class Floating
        {
            public Text Text;
            public float Age;
        }

        static readonly Color[] Palette =
        {
            Hex("E8605A"), Hex("3D8BE8"), Hex("34A868"), Hex("9B6BD3"),
            Hex("F08A24"), Hex("159E9E"), Hex("D6589F"), Hex("56657A")
        };
        static readonly Color Night = Hex("17242F"), Panel = Hex("223444"), Soft = Hex("93A9BC"), Gold = Hex("FFC53D"), Good = Hex("4CD787");

        Server server;
        readonly Client client = new Client();
        readonly Dictionary<string, Avatar> avatars = new Dictionary<string, Avatar>();
        readonly List<RectTransform> coins = new List<RectTransform>();
        readonly List<Row> rows = new List<Row>();
        readonly List<Row> resultRows = new List<Row>();
        readonly List<Image> milestones = new List<Image>();
        GameObject results;
        Text percentText, resultsTeam;
        Button exitButton;
        Image goalShine;
        float shownFill;
        string localAddress = "";
        readonly List<Floating> floating = new List<Floating>();
        RectTransform root, map, goalFill;
        GameObject menu, hud;
        InputField nameInput, addressInput;
        Text goalText, statusText, menuError, toast;
        Image statusDot;
        float sendTimer, toastTime;
        string myName = "", hostError = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() => new GameObject("OctoWalk").AddComponent<GameView>();

        void Start()
        {
            Application.runInBackground = true; // both windows must keep updating
            Application.targetFrameRate = 60;
            if (!Application.isEditor) Screen.SetResolution(1280, 720, false);

            var canvas = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            root = (RectTransform)canvas.transform;

            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
                es.AddComponent<InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }

            Box(root, 0, 0, 4000, 3000, Night);
            BuildWorld();
            BuildHud();
            BuildResults();
            BuildMenu();
        }

        void OnDestroy()
        {
            client.Leave();
            server?.Stop();
        }

        void BuildWorld()
        {
            Round(root, -240, -56, Rules.Width + 24, Rules.Height + 24, Hex("6FAF62"));
            map = Round(root, -240, -48, Rules.Width, Rules.Height, Hex("A9DB8E")).rectTransform;

            var random = new System.Random(7); // fixed seed: every client sees the same scenery
            for (int i = 0; i < 90; i++)
                Disc(map, random.Next(-670, 670), random.Next(-420, 420), 16, 10, Hex("8FC977"));

            Round(map, 0, 0, Rules.Width, 110, Hex("EFDDB2"));
            Round(map, 0, 0, 110, Rules.Height, Hex("EFDDB2"));
            Disc(map, 0, 0, 260, 260, Hex("EFDDB2"));
            Disc(map, 0, 0, 120, 120, Hex("D9C28F"));
            Disc(map, 0, 0, 84, 84, Hex("7CCBEA"));
            Disc(map, 0, 8, 26, 26, Color.white);

            Disc(map, -440, 248, 300, 200, Hex("E9D9A8"));
            Disc(map, -440, 250, 270, 174, Hex("6EC3E8"));
            Disc(map, -480, 275, 110, 40, Hex("A5DDF2"));

            foreach (var t in new[] { new Vector2(430, 300), new Vector2(560, 230), new Vector2(-590, -300), new Vector2(-470, -340), new Vector2(390, -290), new Vector2(600, -340), new Vector2(240, 360) })
                Tree(t.x, t.y);
            foreach (var f in new[] { new Vector2(-220, 190), new Vector2(250, -170), new Vector2(-300, -190), new Vector2(560, 120) })
                for (int i = 0; i < 7; i++)
                    Disc(map, f.x + random.Next(-45, 45), f.y + random.Next(-30, 30), 14, 14, i % 2 == 0 ? Hex("FF8FB1") : Hex("FFF3A6"));

            for (int i = 0; i < Rules.Coins; i++)
            {
                var coin = Disc(map, 0, 0, 44, 44, Hex("D9901A")).rectTransform;
                Disc(coin, 0, 2, 38, 38, Gold);
                Disc(coin, 0, 2, 22, 22, Hex("FFE593"));
                coin.gameObject.SetActive(false);
                coins.Add(coin);
            }
        }

        void Tree(float x, float y)
        {
            Disc(map, x, y - 52, 100, 34, new Color(0, 0, 0, .15f));
            Round(map, x, y - 28, 24, 56, Hex("8A5A3B"));
            Disc(map, x, y + 14, 112, 100, Hex("3F8F55"));
            Disc(map, x - 14, y + 32, 76, 66, Hex("55AA66"));
            Disc(map, x - 26, y + 42, 30, 26, Hex("74C37C"));
        }

        void BuildHud()
        {
            hud = Group(root, "HUD");
            var h = hud.transform;

            Round(h, -240, 470, Rules.Width, 110, Panel);
            goalText = Label(h, "", -590, 499, 640, 36, 28, Color.white, TextAnchor.MiddleLeft);
            Label(h, "Team reward: +" + Rules.GoalBonus + " points each", 110, 499, 640, 36, 24, Gold, TextAnchor.MiddleRight);
            Round(h, -240, 450, 1348, 48, Hex("41596E")); // border
            Round(h, -240, 450, 1340, 40, Night);
            goalFill = Round(h, -906, 450, 32, 32, Gold).rectTransform;
            goalFill.pivot = new Vector2(0, .5f);
            goalShine = Round(goalFill, 0, 7, 0, 9, new Color(1, 1, 1, .35f));
            var shine = goalShine.rectTransform;
            shine.anchorMin = new Vector2(0, .5f);
            shine.anchorMax = new Vector2(1, .5f);
            shine.sizeDelta = new Vector2(-20, 9);
            for (int i = 1; i <= 3; i++) milestones.Add(Disc(h, -910 + 335 * i, 450, 18, 18, Soft));
            percentText = Label(h, "", -75, 450, 140, 34, 22, Color.white);
            percentText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2, -2);

            Round(h, 710, 9, 440, 1032, Panel);
            Label(h, "LEADERBOARD", 710, 480, 400, 40, 32, Color.white);
            BuildRows(h, rows, 710, 410, 400);

            var walk = Button(h, "Walk +10 steps (simulated)", 710, -300, 400, 76, Hex("34A868"), () => client.SendSimulatedSteps());
            walk.navigation = new Navigation { mode = Navigation.Mode.None };
            Label(h, "Move: WASD or arrows\nSpace: simulated steps", 710, -380, 400, 60, 22, Soft);
            Button(h, "Leave game", 710, -450, 400, 62, Hex("3A5064"), () => client.Watch());

            statusDot = Disc(h, -925, -527, 18, 18, Good);
            statusText = Label(h, "", -240, -527, 1340, 30, 22, Soft, TextAnchor.MiddleLeft);
            toast = Label(h, "", -240, 360, 900, 50, 34, Color.white);
            toast.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(3, -3);
        }

        void BuildRows(Transform parent, List<Row> list, float x, float top, float width)
        {
            float half = width / 2;
            for (int i = 0; i < Rules.MaxPlayers; i++)
            {
                var card = Round(parent, x, top - i * 82, width, 74, Night);
                var t = card.transform;
                list.Add(new Row
                {
                    Root = card.gameObject, Card = card,
                    Colour = Disc(t, -half + 35, 0, 46, 46, Color.white),
                    Dot = Disc(t, -half + 52, -16, 18, 18, Good),
                    Name = Label(t, "", -half + 180, 14, 220, 32, 26, Color.white, TextAnchor.MiddleLeft),
                    Info = Label(t, "", -half + 180, -18, 220, 28, 20, Soft, TextAnchor.MiddleLeft),
                    Points = Label(t, "", half - 62, 0, 100, 50, 32, Gold, TextAnchor.MiddleRight)
                });
            }
        }

        void BuildResults()
        {
            results = Group(root, "Results");
            var r = results.transform;
            Box(r, 0, 0, 4000, 3000, new Color(.06f, .1f, .14f, .85f));
            Round(r, 0, 0, 760, 1040, Panel);
            Label(r, "LIVE LEADERBOARD", 0, 470, 700, 50, 40, Color.white);
            resultsTeam = Label(r, "", 0, 420, 700, 36, 24, Gold);
            BuildRows(r, resultRows, 0, 350, 640);
            Button(r, "Rejoin game", -165, -350, 310, 76, Hex("34A868"), () => client.Rejoin());
            exitButton = Button(r, "Exit to menu", 165, -350, 310, 76, Hex("3A5064"), Leave);
            Label(r, "Updates live while others keep playing.", 0, -430, 700, 36, 22, Soft);
        }

        void BuildMenu()
        {
            menu = Group(root, "Menu");
            var m = menu.transform;
            Box(m, 0, 0, 4000, 3000, new Color(.06f, .1f, .14f, .65f));
            Round(m, 0, -8, 660, 760, new Color(0, 0, 0, .3f));
            var card = Round(m, 0, 0, 660, 760, Panel).transform;

            Bird(card, 0, 285, Palette[1]);
            Label(card, "OctoWalk", 0, 190, 600, 70, 60, Color.white);
            Label(card, "Walk together. Collect coins. Beat the team goal.", 0, 135, 600, 36, 24, Soft);

            Label(card, "YOUR NAME", 0, 80, 520, 30, 20, Soft, TextAnchor.MiddleLeft);
            nameInput = Field(card, "Player" + UnityEngine.Random.Range(10, 99), 0, 35, 12);
            Button(card, "Host a game", 0, -55, 520, 80, Hex("34A868"), Host);

            Label(card, "HOST ADDRESS  (127.0.0.1 = this computer)", 0, -135, 520, 30, 20, Soft, TextAnchor.MiddleLeft);
            addressInput = Field(card, "127.0.0.1", 0, -180, 40);
            Button(card, "Join a game", 0, -270, 520, 80, Hex("3D8BE8"), () =>
            {
                hostError = "";
                myName = Rules.CleanName(nameInput.text);
                client.Join(addressInput.text, nameInput.text);
            });
            menuError = Label(card, "", 0, -345, 600, 50, 20, Hex("FF9C94"));
        }

        void Host()
        {
            hostError = "";
            var s = new Server();
            try { s.Start(); }
            catch (System.Net.Sockets.SocketException e)
            {
                hostError = "Cannot host on port " + Rules.Port + ": " + e.Message + ". If a host is already open, use Join.";
                return;
            }
            server = s;
            localAddress = Rules.LocalAddress();
            myName = Rules.CleanName(nameInput.text);
            client.Join("127.0.0.1", nameInput.text);
        }

        void Leave()
        {
            client.Leave();
            server?.Stop();
            server = null;
            foreach (var a in avatars.Values) Destroy(a.Root.gameObject);
            avatars.Clear();
            toastTime = 0;
        }

        void Update()
        {
            if (menu == null) return;
            client.Update();
            ReadInput();

            var world = client.World;
            menu.SetActive(!client.Active || world == null);
            hud.SetActive(client.Active && world != null && !client.Watching);
            results.SetActive(client.Active && world != null && client.Watching);
            menuError.text = hostError.Length > 0 ? hostError :
                client.Active ? (client.Error.Length > 0 ? client.Error : "Connecting...") : client.Error;

            AnimateCoins(world);
            AnimateFloating();
            if (world == null) return;

            DrawPlayers(world);
            DrawBoard(world, rows);
            DrawBoard(world, resultRows);
            resultsTeam.text = "Team steps " + world.TeamSteps.ToString("N0") + " / " + Rules.TeamGoal.ToString("N0");
            exitButton.GetComponentInChildren<Text>().text = server != null ? "End session" : "Exit to menu";

            goalText.text = world.TeamSteps >= Rules.TeamGoal
                ? "Team goal reached!  " + world.TeamSteps.ToString("N0") + " steps"
                : "Team challenge  " + world.TeamSteps.ToString("N0") + " / " + Rules.TeamGoal.ToString("N0") + " steps";
            float goal = Mathf.Clamp01(world.TeamSteps / (float)Rules.TeamGoal);
            shownFill = Mathf.MoveTowards(shownFill, goal, Time.unscaledDeltaTime * .6f); // glides to the new value
            goalFill.gameObject.SetActive(shownFill > 0);
            goalFill.sizeDelta = new Vector2(Mathf.Max(32, 1332 * shownFill), 32);
            goalFill.GetComponent<Image>().color = goal >= 1 ? Good : Gold;
            for (int i = 0; i < milestones.Count; i++)
                milestones[i].color = goal >= (i + 1) * .25f ? Color.white : Soft;
            percentText.text = Mathf.FloorToInt(goal * 100) + "%";

            statusDot.color = client.Connected ? Good : Hex("FF7A70");
            statusText.text = client.Connected ? "Connected. All steps are simulated." + (server != null ? "   Others join with: " + localAddress : "") : "Connection lost. Reconnecting... " + client.Error;
            toastTime -= Time.unscaledDeltaTime;
            toast.enabled = toastTime > 0;
        }

        void ReadInput()
        {
            var move = Vector2.zero;
            bool simulate = false;
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k != null && Application.isFocused)
            {
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) move.x -= 1;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) move.x += 1;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) move.y -= 1;
                if (k.wKey.isPressed || k.upArrowKey.isPressed) move.y += 1;
                simulate = k.spaceKey.wasPressedThisFrame;
            }
#else
            if (Application.isFocused)
            {
                move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                simulate = Input.GetKeyDown(KeyCode.Space);
            }
#endif
            if (client.Watching) move = Vector2.zero;
            else if (simulate) client.SendSimulatedSteps();
            sendTimer += Time.unscaledDeltaTime;
            if (sendTimer < .05f) return; // also works as the "I am still here" message
            sendTimer = 0;
            client.SendInput(move.x, move.y);
        }

        static Vector2 ToMap(float x, float y) => new Vector2(x - Rules.Width / 2, y - Rules.Height / 2);

        void AnimateCoins(WorldState world)
        {
            for (int i = 0; i < coins.Count; i++)
            {
                bool on = world != null && i < world.Coins.Count;
                coins[i].gameObject.SetActive(on);
                if (!on) continue;
                coins[i].anchoredPosition = ToMap(world.Coins[i][0], world.Coins[i][1]) + new Vector2(0, Mathf.Sin(Time.time * 3 + i) * 5);
                coins[i].localScale = new Vector3(.75f + .25f * Mathf.Abs(Mathf.Cos(Time.time * 2 + i)), 1, 1);
            }
        }

        void DrawPlayers(WorldState world)
        {
            foreach (var p in world.Players)
            {
                var target = ToMap(p.X, p.Y);
                bool me = string.Equals(p.Name, myName, StringComparison.OrdinalIgnoreCase);
                if (!avatars.TryGetValue(p.Name, out var a))
                {
                    a = avatars[p.Name] = MakeAvatar(p, me);
                    a.Root.anchoredPosition = target;
                    if (!me && p.Online) Toast(p.Name + " joined");
                }
                else if (a.Online != p.Online) Toast(p.Name + (p.Online ? " is back" : " went offline"));

                if (p.Points > a.Points) Float("+" + (p.Points - a.Points), target + new Vector2(0, 60));
                a.Points = p.Points;
                a.Online = p.Online;

                var from = a.Root.anchoredPosition;
                a.Root.anchoredPosition = Vector2.Lerp(from, target, 1 - Mathf.Exp(-18 * Time.unscaledDeltaTime));
                // Waddle while walking.
                bool walking = Vector2.Distance(from, target) > 4;
                a.Bird.localRotation = Quaternion.Euler(0, 0, walking ? Mathf.Sin(Time.time * 14) * 9 : 0);
                a.Group.alpha = p.Online ? 1 : .35f;
                a.Name.text = p.Name + (me ? " (you)" : "") + (p.Online ? "" : " - offline");
            }

            // Characters lower on the map are drawn in front.
            foreach (var a in avatars.Values.OrderByDescending(v => v.Root.anchoredPosition.y)) a.Root.SetAsLastSibling();
        }

        Avatar MakeAvatar(PlayerState p, bool me)
        {
            var holder = Group(map, p.Name).GetComponent<RectTransform>();
            holder.sizeDelta = Vector2.zero;
            Disc(holder, 0, -36, 70, 24, new Color(0, 0, 0, .2f));
            if (me) Disc(holder, 0, -36, 90, 34, new Color(1, 1, 1, .55f));
            var bird = Bird(holder, 0, 0, Palette[p.Color % Palette.Length]);
            var tag = Round(holder, 0, 66, 200, 34, new Color(.09f, .14f, .18f, .85f));
            return new Avatar
            {
                Root = holder, Bird = bird, Group = holder.gameObject.AddComponent<CanvasGroup>(),
                Name = Label(tag.transform, p.Name, 0, 0, 200, 34, 19, Color.white),
                Online = p.Online, Points = p.Points
            };
        }

        static RectTransform Bird(Transform parent, float x, float y, Color colour)
        {
            var bird = Group(parent, "Bird").GetComponent<RectTransform>();
            bird.sizeDelta = Vector2.zero;
            bird.anchoredPosition = new Vector2(x, y);
            Disc(bird, -14, -34, 26, 14, Hex("F59B23"));
            Disc(bird, 14, -34, 26, 14, Hex("F59B23"));
            Disc(bird, -30, -6, 20, 40, colour);
            Disc(bird, 30, -6, 20, 40, colour);
            Disc(bird, 0, 0, 62, 74, colour);
            Disc(bird, 0, -10, 44, 48, Color.white);
            foreach (var side in new[] { -11, 11 })
            {
                Disc(bird, side, 16, 18, 20, Color.white);
                Disc(bird, side, 15, 9, 11, Night);
            }
            Disc(bird, 0, 3, 22, 13, Hex("F59B23"));
            return bird;
        }

        void DrawBoard(WorldState world, List<Row> list)
        {
            var ranked = world.Players.OrderByDescending(p => p.Points).ThenByDescending(p => p.Steps).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var row = list[i];
                row.Root.SetActive(i < ranked.Count);
                if (i >= ranked.Count) continue;
                var p = ranked[i];
                bool me = string.Equals(p.Name, myName, StringComparison.OrdinalIgnoreCase);
                row.Card.color = me ? Hex("35516B") : Night;
                row.Colour.color = Palette[p.Color % Palette.Length];
                row.Dot.color = p.Online ? Good : Hex("7C8793");
                row.Name.text = (i + 1) + ". " + p.Name;
                row.Info.text = p.Steps.ToString("N0") + " steps  |  " + (p.Online ? "online" : "offline");
                row.Points.text = p.Points.ToString("N0");
            }
        }

        void Toast(string message)
        {
            toast.text = message;
            toastTime = 2.5f;
        }

        void Float(string value, Vector2 position)
        {
            var text = Label(map, value, position.x, position.y, 160, 50, 40, Gold);
            text.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(3, -3);
            floating.Add(new Floating { Text = text });
        }

        void AnimateFloating()
        {
            for (int i = floating.Count - 1; i >= 0; i--)
            {
                var f = floating[i];
                f.Age += Time.unscaledDeltaTime;
                f.Text.rectTransform.anchoredPosition += new Vector2(0, 80 * Time.unscaledDeltaTime);
                f.Text.color = new Color(Gold.r, Gold.g, Gold.b, 1 - f.Age);
                if (f.Age < 1) continue;
                Destroy(f.Text.gameObject);
                floating.RemoveAt(i);
            }
        }
    }
}
