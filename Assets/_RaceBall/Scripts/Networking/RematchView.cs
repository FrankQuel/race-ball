using System;
using System.Linq;
using RaceBall.StageTwo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaceBall.StageThree
{
    internal sealed class RematchView
    {
        private readonly OnlineGame session;
        private readonly RectTransform panel;
        private readonly TMP_Text[] rows;
        private readonly TMP_Text status;
        private readonly Button yes, no;
        private bool submitted;

        public RematchView(RectTransform root, OnlineGame session)
        {
            this.session = session;
            panel = UiKit.Panel("Rematch vote", root, 0, 0, 960, 620);
            UiKit.Label("PLAY AGAIN?", panel, 0, 238, 880, 74, 62, title: true);
            status = UiKit.Label("", panel, 0, 167, 835, 48, 32, color: UiKit.Cyan);
            rows = session.Room.players.Select((_, i) => UiKit.Label("", panel, 0, 83 - 67 * i,
                798, 52, 32, TextAlignmentOptions.MidlineLeft)).ToArray();
            yes = UiKit.Button("YES", panel, -184, -197, 305, 73, () => Vote(true), true);
            no = UiKit.Button("NO", panel, 184, -197, 305, 73, () => Vote(false));
            MenuFocus.OnNavigation(yes);
        }

        private void Vote(bool accept)
        {
            if (submitted || session.Pending || session.Room?.phase != SessionPhase.Vote) return;
            submitted = true;
            yes.interactable = no.interactable = false;
            session.Command("vote", ready: accept);
        }

        public void Update()
        {
            var room = session.Room;
            if (room?.phase != SessionPhase.Vote) return;
            int accepted = room.players.Count(p => p.connected && p.vote == RematchVote.Accepted);
            bool rejected = room.players.Any(p => !p.connected || p.vote == RematchVote.Declined);
            int seconds = Math.Max(0, (int)Math.Ceiling(room.phaseEndsAt - session.ServerClock));
            status.text = rejected ? "REMATCH DECLINED" : $"YES  {accepted}/{room.players.Length}                 {seconds:00}s";
            yes.interactable = no.interactable = !submitted && !rejected && seconds > 0 && !session.Pending
                && session.LocalPlayer?.vote == RematchVote.Waiting;
            for (int i = 0; i < rows.Length && i < room.players.Length; i++)
            {
                var player = room.players[i];
                string vote = !player.connected ? "DISCONNECTED" : player.vote switch
                {
                    RematchVote.Accepted => "YES",
                    RematchVote.Declined => "NO",
                    _ => "WAITING FOR VOTE"
                };
                rows[i].text = player.name + "    /    " + vote;
                rows[i].color = player.vote == RematchVote.Accepted && player.connected ? UiKit.Cyan
                    : !player.connected || player.vote == RematchVote.Declined ? UiKit.Amber : UiKit.Text;
            }
        }
    }
}
