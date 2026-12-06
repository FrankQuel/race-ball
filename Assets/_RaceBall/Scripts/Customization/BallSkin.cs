using UnityEngine;

namespace RaceBall.StageTwo
{
    public static class BallSkin
    {
        public static void Apply(Transform player)
        {
            int id = RaceSave.Data.equipped;
            if (id <= 0 || !RaceSave.IsUnlocked(id)) return;
            ApplyVisual(player, id);
        }

        public static void ApplyVisual(Transform player, int id)
        {
            if (id <= 0 || id >= RaceCatalog.Current.skins.Length) return;
            GameObject visual = RaceCatalog.Current.skins[id].visual;
            if (visual == null) return;
            foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
            Object.Instantiate(visual, player, false);
        }
    }
}
