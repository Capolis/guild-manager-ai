using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    internal sealed class CityWalker
    {
        readonly VisualElement root, art, sack;
        readonly CityMotion motion;
        readonly CitySpriteBank sprites;
        readonly CityHeroSkin heroSkin;
        readonly string look;
        readonly bool sideOnly, mirrorEast;
        int direction, activity = -1, step;

        public readonly List<Vector2> Path = new();
        public readonly float Speed;
        public Vector2 Feet { get; private set; }
        public string Destination { get; private set; }
        public float Wait { get; set; }
        public bool Moving => step < Path.Count;

        internal CityWalker(string name, VisualElement parent, string look, float speed, bool hero, bool hasSack,
            Func<VisualElement, Sprite[], CityMotion> animate, CitySpriteBank sprites, CityHeroSkin heroSkin)
        {
            this.look = look;
            this.sprites = sprites;
            this.heroSkin = heroSkin;
            Speed = speed;
            sideOnly = heroSkin != null || look is "Batedor" or "Feiticeiro";
            mirrorEast = look is "Morador11" or "Morador12" or "Morador14" or "Morador16" or "Patrulheiro";

            root = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            root.AddToClassList("town-person");
            root.EnableInClassList("town-person-hero", hero);
            parent.Add(root);

            if (hasSack)
            {
                sack = new VisualElement { name = "saco-de-mercadorias", pickingMode = PickingMode.Ignore };
                sack.AddToClassList("merchant-sack");
                sack.style.backgroundImage = new StyleBackground(sprites.Get("SacoMercador")[0]);
                sack.style.left = Length.Percent(52);
                root.Add(sack);
            }

            art = new VisualElement { name = name + "-sprite", pickingMode = PickingMode.Ignore };
            art.AddToClassList("town-person-art");
            art.EnableInClassList("town-adventure-art", heroSkin != null);
            root.Add(art);
            motion = animate(art, Frames(0, 0));
            SetActivity(0);
        }

        public void Place(Vector2 point)
        {
            Feet = point;
            root.style.left = point.x;
            root.style.top = point.y;
        }

        public void Begin(string destination)
        {
            Destination = destination;
            step = 0;
        }

        public void ClearRoute()
        {
            Path.Clear();
            Destination = null;
            Wait = 0;
            SetActivity(0);
        }

        public bool Move(float dt)
        {
            if (!Moving) return false;
            float distance = Speed * dt;
            while (Moving)
            {
                Vector2 delta = Path[step] - Feet;
                float remaining = delta.magnitude;
                if (remaining > .15f)
                {
                    Face(delta);
                    SetActivity(1);
                    if (distance < remaining)
                    {
                        Place(Feet + delta * (distance / remaining));
                        return false;
                    }
                }
                Place(Path[step++]);
                distance = Mathf.Max(0, distance - remaining);
            }
            Destination = null;
            SetActivity(0);
            return true;
        }

        public bool Ready(float dt)
        {
            Wait -= dt;
            return Wait <= 0;
        }

        public void Show(bool visible) => root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        public void WalkTowards(Vector2 to)
        {
            Vector2 delta = to - Feet;
            if (delta.sqrMagnitude > .02f) Face(delta);
            SetActivity(1);
            Place(to);
        }
        public void CarrySack(bool visible) => sack.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        public void Train() => SetActivity(2);

        public void StandAt(Vector2 point)
        {
            Place(point);
            SetActivity(0);
        }

        void Face(Vector2 delta)
        {
            int next;
            if (sideOnly || Mathf.Abs(delta.x) > Mathf.Abs(delta.y)) next = delta.x < -.1f ? 2 : 1;
            else next = delta.y < 0 ? 3 : 0;
            if (next == direction) return;
            direction = next;
            bool mirror = (sideOnly && direction == 2) || (mirrorEast && direction == 1);
            art.style.scale = new Scale(new Vector3(mirror ? -1 : 1, 1, 1));
            if (sack != null)
            {
                sack.style.left = Length.Percent(direction == 1 ? 13 : 52);
                if (direction == 3) sack.BringToFront();
                else sack.SendToBack();
            }
            ApplyFrames();
        }

        void SetActivity(int next)
        {
            if (next == activity) return;
            activity = next;
            ApplyFrames();
            motion.SetAction(activity);
        }

        void ApplyFrames()
            => motion.UseFrames(Frames(activity, direction));

        Sprite[] Frames(int state, int facing)
        {
            if (heroSkin != null) return heroSkin.Frames(state);
            if (sideOnly) facing = 0;
            string key = state == 2 ? look + "Train" : look + (state == 1 ? "Walk" : "Idle") + facing;
            return sprites.Get(key);
        }
    }
}
