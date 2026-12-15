using System.Collections.Generic;
using System.Linq;
using RaceBall.StageTwo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaceBall.StageThree
{
    internal sealed class NetworkHud
    {
        private readonly NetworkTrack owner;
        private readonly OnlineGame session;
        private RectTransform frame;
        private TMP_Text timer, place, notice, details;
        private Image countdown;
        private bool showingResults;
        private RectTransform resultPanel, spectatorPanel;
        private TMP_Text spectatorStatus, resultFooter;
        private RematchView ballot;
        private readonly Dictionary<string, TMP_Text> labels = new();
        private int countdownStep = -1;
        private int shownTime = -1;

        public NetworkHud(NetworkTrack owner, OnlineGame session) { this.owner = owner; this.session = session; }

        public void Build(List<NetworkTrack.Vehicle> vehicles)
        {
            UiKit.Events();
            frame = UiKit.ScreenFrame("Shared race HUD", 15);
            var catalog = RaceCatalog.Current;
            var room = session.Room;
            string title = catalog.tracks[room.track].title.ToUpperInvariant();
            UiKit.Label(title, frame, -545, 457, 700, 59, 43, TextAlignmentOptions.MidlineLeft, title: true);
            place = UiKit.Label("", frame, -545, 402, 700, 44, 32, TextAlignmentOptions.MidlineLeft, UiKit.Cyan);
            details = UiKit.Label("", frame, -545, 354, 700, 43, 25, TextAlignmentOptions.MidlineLeft, UiKit.Subtle);
            var timerPlate = UiKit.Image("Chronometer frame",frame,Color.white,catalog.timer);
            timerPlate.rectTransform.sizeDelta = new Vector2(431,143);
            timerPlate.rectTransform.anchoredPosition = new Vector2(666,434);
            timer = UiKit.Label("00:00.000",frame,666,435,330,58,47,digits:true);
            notice = UiKit.Label("",frame,0,206,1000,50,36);
            countdown = UiKit.Image("Synchronized countdown",frame,Color.white);
            countdown.rectTransform.anchoredPosition = new Vector2(0,282);
            countdown.rectTransform.sizeDelta = new Vector2(320,320);
            countdown.preserveAspect = true;
            countdown.enabled = false;
            spectatorPanel = UiKit.Panel("Spectating", frame, 0, -337, 955, 151);
            spectatorStatus = UiKit.Label("", spectatorPanel, 0, 0, 903, 125, 28, color: UiKit.Cyan);
            spectatorPanel.gameObject.SetActive(false);
            foreach (var vehicle in vehicles)
                if (vehicle.driver.id != session.LocalId)
                {
                    var label = UiKit.Label(vehicle.driver.name,frame,0,0,360,64,30,color:UiKit.Text);
                    label.text = vehicle.driver.name;
                    label.outlineColor = new Color32(1, 13, 28, 255);
                    label.outlineWidth = .23f;
                    labels.Add(vehicle.driver.id,label);
                }
        }

        public void Update(List<NetworkTrack.Vehicle> vehicles)
        {
            var room = session.Room;
            if (room == null) return;
            if (room.phase == SessionPhase.Results)
            {
                if (!showingResults && session.ServerClock >= room.resultsAt) ShowResults(room);
                if (resultFooter != null)
                {
                    int seconds = Mathf.Max(0, Mathf.CeilToInt((float)(room.phaseEndsAt - session.ServerClock)));
                    resultFooter.text = (room.TournamentOver ? "AWARDS CEREMONY" : room.ranked ? "NEXT TRACK" : "REMATCH VOTE") + $" IN {seconds}s";
                }
            }
            else if (!room.ranked && room.phase == SessionPhase.Vote)
            {
                if (ballot == null)
                {
                    if (resultPanel != null) resultPanel.parent.gameObject.SetActive(false);
                    showingResults = true;
                    spectatorPanel.gameObject.SetActive(false);
                    countdown.enabled = false;
                    notice.text = "";
                    NetworkTrack.SetCursor(false);
                    ballot = new RematchView(frame, session);
                }
                ballot.Update();
            }
            else if (room.phase == SessionPhase.Loading) notice.text = "WAITING FOR DRIVERS TO LOAD";
            else if (room.phase == SessionPhase.Racing) TickRace(room);

            if (session.Pending) notice.text = "RECONNECTING";
            Camera camera = Camera.main;
            foreach (var vehicle in vehicles)
            {
                if (!labels.TryGetValue(vehicle.driver.id,out TMP_Text label) || camera == null) continue;
                Vector3 projected = camera.WorldToScreenPoint(vehicle.controller.transform.position + Vector3.up*.95f);
                label.enabled = projected.z > 0 && projected.x>0 && projected.x<Screen.width && projected.y>0 && projected.y<Screen.height
                    && vehicle.driver.connected && !showingResults;
                if (label.enabled && RectTransformUtility.ScreenPointToLocalPointInRectangle(frame,projected,null,out Vector2 point))
                    label.rectTransform.anchoredPosition=point;
            }
        }

        private void TickRace(RaceRoom room)
        {
            double delta = session.ServerClock - room.startsAt;
            int official = session.LocalPlayer?.times[room.heat] ?? -2;
            int milliseconds = official >= 0 ? official : Mathf.Max(0,(int)(delta*1000));
            if(milliseconds!=shownTime){shownTime=milliseconds;timer.text=RacePresentation.Format(milliseconds);}
            int step = delta < -3 || delta > .66 ? -1 : delta < 0 ? 3 - Mathf.Clamp(Mathf.CeilToInt((float)-delta),1,3) : 3;
            if (step != countdownStep)
            {
                countdownStep=step;
                countdown.enabled=step>=0;
                if (step>=0)
                {
                    countdown.sprite=RaceCatalog.Current.countdown[step];
                    RaceAudio.Instance?.Countdown(step==3);
                }
            }
            if(step>=0)
            {
                float phase = step==3 ? (float)delta/.66f : Mathf.Repeat((float)(delta+3),1f);
                countdown.color = new Color(1,1,1,Mathf.Clamp01(phase*13)*(1-Mathf.InverseLerp(.77f,1,phase)));
                countdown.rectTransform.localScale=Vector3.one*Mathf.Lerp(1.16f,1f,Mathf.SmoothStep(0,1,phase*4));
            }

            RaceMember local = session.LocalPlayer;
            int rank = local == null ? 0 : 1, done = 0, dnf = 0;
            foreach (RaceMember player in room.players)
            {
                int time = player.times[room.heat];
                if (time >= 0) done++;
                else if (time == -1) dnf++;
                if (local != null && player.id != local.id && Ahead(player, local, room.heat)) rank++;
            }
            int count = room.players.Length;
            place.text = $"POSITION {rank}/{count}    FINISHED {done}/{count}";
            if(room.ranked)
            {
                int accumulated=session.LocalPlayer?.times.Take(room.heat).Where(t=>t>=0).Sum() ?? 0;
                details.text=$"TRACK {room.heat+1}/4    TOTAL {RacePresentation.Format(accumulated)}";
            }
            else details.text="CHECKPOINT " + (session.LocalPlayer?.checkpoint ?? 0);
            notice.text = "";
            bool watching = official != -2;
            spectatorPanel.gameObject.SetActive(watching);
            if (watching)
            {
                int remaining = Mathf.Max(0, Mathf.CeilToInt((float)(room.closesAt - session.ServerClock)));
                string waiting = room.players.Any(p => !p.connected && p.times[room.heat] == -2)
                    ? "  •  RECONNECTING DRIVER" : "";
                var target = owner.Spectated;
                var driver = target == null ? null : room.players.FirstOrDefault(p => p.id == target.id);
                string focus = driver == null ? "WAITING FOR OFFICIAL RESULTS"
                    : $"WATCHING {driver.name}  •  CHECKPOINT {driver.checkpoint}    [Q / E]";
                string finish = official >= 0 ? $"RACE FINISHED  {RacePresentation.Format(official)}  •  P{rank}" : "DNF";
                spectatorStatus.text = $"{finish}   |   {done}/{count} FINISHED  •  {dnf} DNF  •  {remaining:00}s LEFT{waiting}\n{focus}";
            }
        }

        private static bool Ahead(RaceMember opponent, RaceMember local, int round)
        {
            int other = opponent.times[round], thisTime = local.times[round];
            if (other >= 0) return thisTime < 0 || other < thisTime;
            if (thisTime >= 0) return false;
            if (other != thisTime) return other == -2;
            if (opponent.checkpoint != local.checkpoint) return opponent.checkpoint > local.checkpoint;
            if (opponent.segment != local.segment) return opponent.segment > local.segment;
            return opponent.slot < local.slot;
        }

        private RectTransform ResultPanel(string title)
        {
            showingResults = true;
            NetworkTrack.SetCursor(false);
            var layer = UiKit.Rect(title, frame, 0, 0, 0, 0);
            UiKit.Fill(layer);
            Image shade = UiKit.Image("Race backdrop", layer, new Color(.01f, .024f, .07f, .68f));
            shade.raycastTarget = true;
            UiKit.Fill(shade.rectTransform);
            owner.StartCoroutine(UiKit.Reveal(layer.gameObject.AddComponent<CanvasGroup>(), .22f));
            return UiKit.Panel(title, layer, 0, 0, 1375, 720);
        }
        private void ShowResults(RaceRoom room)
        {
            countdown.enabled = false;
            notice.text = "";
            spectatorPanel.gameObject.SetActive(false);
            RaceAudio.Instance?.Results();
            bool final = room.TournamentOver;
            string title = final ? "GLOBAL RANKING RESULTS" : room.ranked ? $"TRACK {room.heat + 1}/4 RESULTS" : "RACE RESULTS";
            Transform pane = resultPanel = ResultPanel(title);
            UiKit.Label(title, pane, 0, 281, 1275, 86, 72, title: true);
            var standings = RaceStandings.Score(room, final);
            var totals = RaceStandings.Score(room, true).ToDictionary(row => row.member.id);
            if (final)
                UiKit.Label("TRACK 1       TRACK 2       TRACK 3       TRACK 4       TOTAL       POINTS",
                    pane, 276, 194, 790, 42, 23, color: UiKit.Cyan);
            else if (room.ranked)
                UiKit.Label(RaceCatalog.Current.tracks[room.track].title.ToUpperInvariant(), pane, 0, 195, 1000, 46, 30, color: UiKit.Cyan);
            for (int i = 0; i < standings.Length; i++)
            {
                var line = standings[i];
                RaceMember player = line.member;
                Color color = line.completed && line.place == 1 ? UiKit.Amber : UiKit.Text;
                float y = 118 - i * 124;
                var skin = RaceCatalog.Current.skins[player.skin];
                Image ball = UiKit.Image("Skin used", pane, Color.white, skin.thumbnail);
                ball.rectTransform.anchoredPosition = new Vector2(-475, y);
                ball.rectTransform.sizeDelta = new Vector2(94, 94);
                UiKit.Label(line.completed ? $"#{line.place}" : "DNF", pane, -591, y, 108, 56, 32, color: color, digits: true);
                UiKit.Label(player.name, pane, -276, y + 17, 286, 56, 33, TextAlignmentOptions.MidlineLeft, color, title: true);
                UiKit.Label(skin.title, pane, -276, y - 26, 286, 42, 22, TextAlignmentOptions.MidlineLeft);
                var total = totals[player.id];
                string times = final
                    ? string.Join("    ", player.times.Select(FormatResult)) + $"    {FormatResult(line.completed ? line.total : -1)}    {(line.completed ? RaceStandings.Points(line.place) : 0)}"
                    : room.ranked ? $"TRACK  {FormatResult(player.times[room.heat])}         TOTAL  {FormatResult(total.completed ? total.total : -1)}"
                    : FormatResult(player.times[room.heat]);
                UiKit.Label(times, pane, 276, y, 790, 50, final ? 23 : 34, digits: true);
            }
            resultFooter = UiKit.Label("", pane, 0, -273, 950, 58, 34, color: UiKit.Cyan);
        }

        private static string FormatResult(int time) => time < 0 ? "DNF" : RacePresentation.Format(time);

        public void Dispose() { if(frame!=null)Object.Destroy(frame.parent.gameObject); }
    }
}
