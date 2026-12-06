using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A room boundary in the manor: the carved double doors on the back wall slam shut and a line of haunted suits
    /// of armour marches out across the floor to block the way (a CrowdWall of armour); when the room is won the
    /// doors swing open and the armour steps back against the walls. Built by AgentScripts/ManorStage.cs.
    /// </summary>
    public class ManorGate : MonoBehaviour
    {
        [SerializeField] CrowdWall armour;
        [SerializeField] SpriteRenderer door;
        [SerializeField] Sprite doorClosed, doorOpen;

        public bool Closed => armour && armour.Closed;

        void Start() => ShowDoor(Closed);

        public void Close()
        {
            if (Closed) return;
            ShowDoor(true);
            Sfx.Play("door_heavy_slam", 0.8f, 1f, 0.04f);
            var cam = Camera.main ? Camera.main.GetComponent<CameraFollow>() : null;
            if (cam) cam.Shake(0.15f, 0.3f);
            if (armour) armour.Close();
        }

        public void Open()
        {
            if (!Closed) return;
            ShowDoor(false);
            Sfx.Play("door_heavy_open", 0.75f, 1f, 0.04f);
            if (armour) armour.Open();
        }

        void ShowDoor(bool closed)
        {
            if (door && doorClosed && doorOpen) door.sprite = closed ? doorClosed : doorOpen;
        }
    }
}
