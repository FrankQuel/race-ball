using UnityEngine;

namespace RaceBall.StageThree
{
    internal static class OnlinePracticePanel
    {
        public static RectTransform Open(Transform parent, OnlineGame game, System.Action close)
        {
            var panel = StageTwo.UiKit.Panel("Multiplayer Debug Tools", parent, 0, 0, 1050, 585);
            StageTwo.UiKit.Label("MULTIPLAYER DEBUG TOOLS", panel, 0, 219, 930, 74, 55, title:true);
            StageTwo.UiKit.Label("DEVELOPMENT  •  LOCAL RACE AUTHORITY", panel, 0, 162, 760, 35, 25,color:StageTwo.UiKit.Cyan);
            StageTwo.UiKit.Button("ADD BOT",panel,-352,93,240,57,game.PracticeBot);
            StageTwo.UiKit.Button("120 MS INPUT DELAY",panel,0,93,297,57,()=>game.PracticeConditions(120,0));
            StageTwo.UiKit.Button("120 MS + 8% INPUT LOSS",panel,352,93,312,57,()=>game.PracticeConditions(120,8));
            for(int index=1;index<=2;index++)
            {
                int slot=index;
                float y=40-index*74;
                StageTwo.UiKit.Label("BOT "+slot,panel,-421,y,110,45,27);
                StageTwo.UiKit.Button("READY",panel,-291,y,128,55,()=>game.PracticeChange(slot,true));
                StageTwo.UiKit.Button("NOT READY",panel,-142,y,157,55,()=>game.PracticeChange(slot,false));
                StageTwo.UiKit.Button("NEXT SKIN",panel,34,y,160,55,()=>game.PracticeChange(slot,true,true));
                StageTwo.UiKit.Button("DISCONNECT",panel,224,y,175,55,()=>game.PracticeRemove(slot,false));
                StageTwo.UiKit.Button("RECONNECT",panel,422,y,175,55,()=>game.PracticeReconnect(slot));
            }
            StageTwo.UiKit.Button("REMOVE LAST BOT",panel,-321,-194,252,57,()=>
            {
                var players=game.Room?.players;
                if(players==null)return;
                for(int i=players.Length-1;i>=0;i--) if(players[i].bot) {game.PracticeRemove(players[i].slot);break;}
            });
            StageTwo.UiKit.Button("RESET IMPAIRMENT",panel,0,-194,253,57,()=>game.PracticeConditions(0,0));
            var back=StageTwo.UiKit.Button("CLOSE",panel,335,-194,194,57,close,true);
            StageTwo.MenuFocus.OnNavigation(back);
            return panel;
        }
    }
}
