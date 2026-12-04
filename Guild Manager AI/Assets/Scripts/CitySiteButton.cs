using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    [UxmlElement]
    public partial class CitySiteButton : Button
    {
        CityViews.Facade facade;
        VisualElement artwork;

        internal void Show(CityViews.Facade value, bool highlight)
        {
            facade = value;
            artwork ??= this.Q(className: "building");
            artwork.style.backgroundImage = new StyleBackground(facade.Display(highlight));
        }

        internal static Rect FitPicture(Rect bounds, float width, float height)
        {
            float factor = Mathf.Min(bounds.width / width, bounds.height / height);
            if (!(factor > 0)) return Rect.zero;
            Vector2 size = new Vector2(width, height) * factor;
            return new Rect(bounds.center - size * .5f, size);
        }

        public override bool ContainsPoint(Vector2 localPoint)
        {
            if (facade == null || artwork == null || !base.ContainsPoint(localPoint)) return false;
            Vector2 point = this.ChangeCoordinatesTo(artwork, localPoint);
            var image = facade.Normal;
            Rect picture = FitPicture(artwork.contentRect, image.width, image.height);
            if (!picture.Contains(point)) return false;
            int x = Mathf.FloorToInt((point.x - picture.x) / picture.width * image.width);
            int y = Mathf.FloorToInt((point.y - picture.y) / picture.height * image.height);
            return facade.IsSolid(x, image.height - 1 - y);
        }
    }
}
