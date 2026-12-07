using System;
using System.Linq;
using RaceBall.StageTwo;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaceBall.StageThree
{
    public sealed class OnlineMenuView : MonoBehaviour
    {
        private sealed class DriverRow
        {
            public TMP_Text name, status;
            public BallPreview preview;
            public string id;
            public int skin = -1;
        }

        private readonly string[] difficulty = { "EASY / MEDIUM", "MEDIUM", "HARD", "EXPERT" };
        private OnlineGame game;
        private RectTransform view, dialog;
        private FrontEnd front;
        private TMP_Text status, code, trackName, trackDifficulty, population;
        private Image card;
        private Button ready, start, changeTrack, copier, create, join, connection;
        private DriverRow[] rows;
        private RectTransform standingsRoot;
        private RankingRow[] previousBoard;
        private string mode;
        private int previousRevision = -1;
        private bool autoQueue;

        public void Build(FrontEnd frontEnd, RectTransform root, string page)
        {
            game = OnlineGame.Current;
            front = frontEnd;
            view = root;
            mode = page;
            switch(page)
            {
                case "entry": Entry(); break;
                case "lobby": Lobby(game.Room?.ranked == true); break;
                case "queue":
                    autoQueue = true;
                    Lobby(true);
                    game.Begin("queue");
                    break;
                case "board": Leaderboard(); break;
                case "ranked-wait": RankedWaiting(); break;
            }
            if (RaceEnvironment.Production && mode is "entry" or "queue" or "board" or "ranked-wait")
                connection = UiKit.Button("SERVER CONNECTION", view, -315, -434, 300, 62, ShowConnection);
        }

        private void ShowConnection()
        {
            if (dialog != null || game.Pending || game.Room != null) return;
            dialog = UiKit.Panel("Server connection", view, 0, 0, 1130, 626);
            UiKit.Label("SERVER CONNECTION", dialog, 0, 240, 1050, 70, 53, title: true);
            UiKit.Label("Enter the address and certificate fingerprint supplied by the host.",
                dialog, 0, 164, 1040, 53, 29, color: UiKit.Subtle);
            UiKit.Label("SERVER ADDRESS", dialog, -310, 94, 400, 35, 26);
            var address = UiKit.Field(dialog, RaceServerSettings.Endpoint, "HOST:PORT", 0, 40, 990, 58, 260);
            UiKit.Label("SHA-256 CERTIFICATE FINGERPRINT", dialog, -256, -20, 468, 36, 26);
            var fingerprint = UiKit.Field(dialog, RaceServerSettings.Fingerprint, "64 HEX DIGITS", 0, -75, 990, 64, 96);
            var message = UiKit.Label("", dialog, 0, -153, 1030, 54, 27, color: UiKit.Amber);
            bool fromEnvironment = RaceServerSettings.FromEnvironment;
            address.interactable = fingerprint.interactable = !fromEnvironment;
            if (fromEnvironment) message.text = "This installation uses the server settings from its environment.";
            var back = UiKit.Button("BACK", dialog, -179, -246, 276, 62, CloseDialog);
            var save = UiKit.Button("SAVE", dialog, 179, -246, 276, 62, () =>
            {
                if (!game.ConfigureServer(address.text, fingerprint.text, out string error))
                {
                    message.text = error;
                    return;
                }
                CloseDialog();
                if (mode == "queue") front.OpenOnlineQueue();
                else if (mode == "board") game.BoardRequest();
            }, true);
            save.interactable = !fromEnvironment;
            MenuFocus.OnNavigation(fromEnvironment ? back : save);
        }

        private void RankedWaiting()
        {
            var panel = UiKit.Panel("Competitive waiting room", view, 0, -40, 1060, 430);
            UiKit.Label("COMPETITIVE WAITING ROOM", panel, 0, 118, 1000, 64, 48, title: true);
            UiKit.Label("FIND A NEW MATCH TO RACE ALL FOUR CIRCUITS", panel, 0, 40, 990, 52, 30, color: UiKit.Subtle);
            var find = UiKit.Button("FIND MATCH", panel, -290, -80, 270, 66, front.OpenOnlineQueue, true);
            UiKit.Button("VIEW RANKING", panel, 0, -80, 270, 66, front.OpenOnlineBoard);
            UiKit.Button("MAIN MENU", panel, 290, -80, 270, 66, Back);
            MenuFocus.OnNavigation(find);
        }

        private void Entry()
        {
            UiKit.Label("CREATE ROOM",view,-332,146,555,83,56,title:true);
            UiKit.Label("Invite up to two drivers to a private race.",view,-332,46,576,55,29);
            create = UiKit.Button("CREATE ROOM",view,-332,-93,360,74,()=>game.Begin("create"),true);
            UiKit.Label("JOIN ROOM",view,332,146,555,83,56,title:true);
            var input = UiKit.Field(view,"","ROOM CODE",332,40,430,68,6);
            input.onValueChanged.AddListener(value => input.SetTextWithoutNotify(value.ToUpperInvariant()));
            join = UiKit.Button("JOIN ROOM",view,332,-93,360,74,()=>game.Begin("join",input.text),true);
            status=UiKit.Label("",view,0,-302,1140,76,31,color:UiKit.Amber);
            UiKit.Button("BACK",view,-692,-438,238,64,Back);
            if (!RaceEnvironment.Production)
                UiKit.Label("DEVELOPMENT  •  OFFLINE PRACTICE",view,0,-456,700,43,25,color:UiKit.Cyan);
            MenuFocus.OnNavigation(create);
        }

        private void Lobby(bool ranked)
        {
            population=UiKit.Label("",view,-493,312,630,47,31,TextAlignmentOptions.MidlineLeft,UiKit.Cyan);
            rows=new DriverRow[3];
            for(int slot=0;slot<3;slot++)
            {
                float y=181-slot*161;
                var row = UiKit.Panel("Driver slot "+(slot+1),view,-478,y,644,139);
                var thumb = UiKit.Rect("Lobby 3D display",row,-230,0,135,135);
                thumb.gameObject.AddComponent<RawImage>();
                var preview=thumb.gameObject.AddComponent<BallPreview>();
                rows[slot]=new DriverRow
                { preview=preview,name=UiKit.Label("",row,43,28,426,54,39,TextAlignmentOptions.MidlineLeft,title:true),
                    status=UiKit.Label("",row,43,-28,426,42,26,TextAlignmentOptions.MidlineLeft,UiKit.Subtle) };
                rows[slot].name.enableAutoSizing=true;
                rows[slot].name.fontSizeMin=25;
                rows[slot].name.fontSizeMax=39;
            }

            if(ranked)
            {
                var panel=UiKit.Panel("Tournament briefing",view,472,-15,660,592);
                UiKit.Label("FOUR-TRACK TOURNAMENT",panel,0,208,604,75,45,title:true);
                for(int i=0;i<4;i++) UiKit.Label($"{i+1:00}   {RaceCatalog.Current.tracks[i].title.ToUpperInvariant()}",panel,0,120-i*72,548,55,32,TextAlignmentOptions.MidlineLeft);
                UiKit.Label("Fastest valid total time wins.",panel,0,-199,560,49,29,color:UiKit.Cyan);
                var back=UiKit.Button("CANCEL",view,-680,-434,235,62,Back);
                UiKit.Button("VIEW RANKING",view,546,-434,296,62,()=>{game.Leave();front.OpenOnlineBoard();},true);
                MenuFocus.OnNavigation(back);
            }
            else
            {
                code=UiKit.Label("",view,551,409,417,57,31,digits:true,color:UiKit.Cyan);
                copier=UiKit.Button("COPY",view,813,409,118,46,()=>
                {
                    if(game.Room==null)return;
                    GUIUtility.systemCopyBuffer=game.Room.code;
                    status.text="ROOM CODE COPIED";
                });
                card=UiKit.Image("Track in rotation",view,Color.white);
                card.preserveAspect=true;
                card.rectTransform.anchoredPosition=new Vector2(477,89);
                card.rectTransform.sizeDelta=new Vector2(544,389);
                trackName=UiKit.Label("",view,477,-153,615,65,49,title:true);
                trackDifficulty=UiKit.Label("",view,477,-210,615,48,26,color:UiKit.Cyan);
                changeTrack=UiKit.Button("CHANGE TRACK",view,477,-285,245,56,TrackPicker);
                var back=UiKit.Button("BACK",view,-686,-434,224,62,Back);
                ready=UiKit.Button("READY",view,127,-434,232,63,()=>
                {
                    if(game.LocalPlayer!=null)game.Command("ready",ready:!game.LocalPlayer.ready);
                });
                start=UiKit.Button("START RACE",view,552,-434,279,63,()=>game.Command("start"),true);
                MenuFocus.OnNavigation(back);
            }

            if (!RaceEnvironment.Production)
                UiKit.Button("DEBUG TOOLS",view,-322,-434,239,62,()=>dialog=OnlinePracticePanel.Open(view,game,CloseDialog));
            status=UiKit.Label("",view,0,-361,1180,50,30,color:UiKit.Amber);
        }

        private void TrackPicker()
        {
            if(dialog!=null)return;
            dialog=UiKit.Panel("Choose circuit",view,0,12,1390,785);
            UiKit.Label("CHOOSE A TRACK",dialog,0,326,1140,66,63,title:true);
            for(int i=0;i<4;i++)
            {
                int track=i;
                var option=RaceCatalog.Current.tracks[i];
                UiKit.Card(option.title,option.card,dialog,i%2==0?-260:260,i<2?171:-135,425,277,()=>
                { game.Command("track",track); CloseDialog(); });
            }
            var cancel=UiKit.Button("CANCEL",dialog,0,-322,260,56,CloseDialog);
            StartCoroutine(UiKit.Reveal(dialog.gameObject.AddComponent<CanvasGroup>()));
            MenuFocus.OnNavigation(cancel);
        }

        private void CloseDialog()
        {
            if(dialog!=null){dialog.gameObject.SetActive(false); Destroy(dialog.gameObject); dialog=null;}
            MenuFocus.OnNavigation(changeTrack);
        }

        private void Leaderboard()
        {
            var panel=UiKit.Panel("Global standings",view,0,14,1451,744);
            UiKit.Label("DRIVER",panel,-436,306,510,45,25,TextAlignmentOptions.MidlineLeft,UiKit.Cyan);
            UiKit.Label("PLAYED",panel,-28,306,174,45,25,color:UiKit.Cyan);
            UiKit.Label("WINS",panel,139,306,130,45,25,color:UiKit.Cyan);
            UiKit.Label("BEST TOTAL",panel,344,306,229,45,25,color:UiKit.Cyan);
            UiKit.Label("POINTS",panel,592,306,185,45,25,color:UiKit.Cyan);
            standingsRoot=UiKit.Rect("Leaderboard rows",panel,0,0,1448,720);
            status=UiKit.Label("",view,0,-387,1150,44,27,color:UiKit.Amber);
            var back=UiKit.Button("BACK",view,-620,-451,223,62,Back);
            UiKit.Button("REFRESH",view,316,-451,223,62,game.BoardRequest);
            UiKit.Button("FIND MATCH",view,643,-451,249,62,front.OpenOnlineQueue,true);
            MenuFocus.OnNavigation(back);
            game.BoardRequest();
        }

        private void PaintBoard(RankingRow[] board)
        {
            foreach(Transform item in standingsRoot) Destroy(item.gameObject);
            if(board.Length==0) UiKit.Label("NO RESULTS YET",standingsRoot,0,0,900,60,38);
            for(int i=0;i<Mathf.Min(10,board.Length);i++)
            {
                RankingRow row=board[i]; float y=232-i*55;
                UiKit.Label($"{i+1:00}   {row.name}",standingsRoot,-436,y,510,46,31,TextAlignmentOptions.MidlineLeft);
                UiKit.Label(row.tournaments.ToString(),standingsRoot,-28,y,140,45,28,digits:true);
                UiKit.Label(row.wins.ToString(),standingsRoot,139,y,130,45,28,digits:true);
                UiKit.Label(row.best>0?RacePresentation.Format(row.best):"—",standingsRoot,344,y,224,45,28,digits:true);
                UiKit.Label(row.points.ToString(),standingsRoot,592,y,180,45,31,digits:true,color:UiKit.Amber);
            }
        }

        private void Update()
        {
            if(game==null)return;
            var room=game.Room;
            if (connection != null) connection.interactable = !game.Pending && room == null && dialog == null;
            if(mode=="ranked-wait")return;
            if(mode=="entry")
            {
                create.interactable=join.interactable=!game.Pending;
                status.text=game.Feedback;
                if(room!=null && !room.ranked && room.phase==SessionPhase.Lobby){front.OpenOnlineLobby();return;}
            }
            else if(mode=="board")
            {
                status.text=game.Feedback;
                if(previousBoard!=game.Board){previousBoard=game.Board;PaintBoard(game.Board);}
            }
            else
            {
                if(room==null && autoQueue){status.text=game.Feedback.Length>0?game.Feedback:"SEARCHING FOR PLAYERS";return;}
                if(room==null || room.phase==SessionPhase.Closed)
                {status.text=game.Feedback.Length>0?game.Feedback:"ROOM CLOSED"; return;}
                if(game.Feedback.Length>0)status.text=game.Feedback;
                else if(room.phase==SessionPhase.Loading)status.text=room.ranked?"MATCH FOUND":"PREPARING THE CIRCUIT";
                else if(room.phase==SessionPhase.Results)status.text="WAITING FOR THE HOST TO RETURN";
                else if(room.ranked)status.text="SEARCHING FOR PLAYERS";
                if(previousRevision!=room.revision)
                {
                    previousRevision=room.revision;
                    Refresh(room);
                }
            }
        }

        private void Refresh(RaceRoom room)
        {
            population.text=$"PLAYERS CONNECTED  {room.players.Count(x=>x.connected)}/3";
            for(int i=0;i<rows.Length;i++)
            {
                DriverRow row=rows[i];
                RaceMember p=room.players.FirstOrDefault(member=>member.slot==i);
                row.name.text=p==null?"WAITING FOR PLAYER":p.name;
                row.status.text=p==null?"OPEN SLOT":!p.connected?"DISCONNECTED":
                    (room.ranked?"CONNECTED":p.ready?"READY":"NOT READY")+(room.host==p.id&&!room.ranked?"  •  HOST":"");
                row.status.color=p?.ready==true&&p.connected?UiKit.Cyan:UiKit.Subtle;
                if(p==null)
                {
                    row.preview.gameObject.SetActive(false);
                    row.id=null;row.skin=-1;
                    continue;
                }
                row.preview.gameObject.SetActive(true);
                if(row.id==null&&row.preview.GetComponent<RawImage>().texture==null)row.preview.Initialize(i+1);
                if(row.id!=p.id||row.skin!=p.skin)
                {row.id=p.id;row.skin=p.skin;row.preview.Show(RaceCatalog.Current.skins[p.skin].visual);}
            }
            if(room.ranked)return;
            bool host=game.LocalId==room.host;
            code.text="ROOM CODE  "+room.code;
            card.sprite=RaceCatalog.Current.tracks[room.track].card;
            trackName.text=RaceCatalog.Current.tracks[room.track].title.ToUpperInvariant();
            trackDifficulty.text=difficulty[room.track];
            changeTrack.gameObject.SetActive(host);
            changeTrack.interactable=room.phase==SessionPhase.Lobby;
            copier.interactable=room.phase==SessionPhase.Lobby;
            start.gameObject.SetActive(host);
            start.interactable=room.phase==SessionPhase.Lobby&&room.players.Length>=2&&room.players.All(p=>p.ready&&p.connected);
            ready.interactable=room.phase==SessionPhase.Lobby;
            UiKit.PaintLabel(ready,game.LocalPlayer?.ready==true?"NOT READY":"READY");
        }

        public void Escape(){if(dialog!=null)CloseDialog();else Back();}
        private void Back(){game.Leave();front.GoHome();}
    }
}
