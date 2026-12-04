using UnityEngine;

namespace GuildManager
{
    public sealed class CityHeroSkin : ScriptableObject
    {
        [SerializeField] Sprite[] idle;
        [SerializeField] Sprite[] walk;
        [SerializeField] Sprite[] train;

        internal Sprite[] Frames(int activity) => activity switch
        {
            1 => walk,
            2 => train,
            _ => idle
        };
    }
}
