using UnityEngine;
using UnityEngine.UIElements;

namespace GuildManager
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class MainMenu : MonoBehaviour
    {
        VisualElement root;

        void OnEnable()
        {
            var document = GetComponent<UIDocument>().rootVisualElement;
            if (root == document && root != null) return;
            root = document;
            var canLoad = GuildSession.TryRead(out var save);
            root.Q<Button>("load-game").SetEnabled(canLoad);
            root.Q<Label>("save-info").text = canLoad
                ? $"Guilda nível {save.hallLevel}  ·  {save.trips} expedições concluídas"
                : PlayerPrefs.HasKey(GuildSession.SaveKey) ? "Gravação incompatível ou danificada." : "Nenhuma campanha salva.";
            root.Q<Button>("new-game").clicked += () => {
                if (PlayerPrefs.HasKey(GuildSession.SaveKey)) Show("confirm", "cancel");
                else GuildSession.Launch(false);
            };
            root.Q<Button>("replace").clicked += () => GuildSession.Launch(false);
            root.Q<Button>("cancel").clicked += () => Show("main-actions", "new-game");
            root.Q<Button>("load-game").clicked += () => GuildSession.Launch(true);
            root.Q<Button>("options").clicked += () => Show("settings", "volume");
            root.Q<Button>("back").clicked += () => Show("main-actions", "options");
            root.Q<Button>("quit").clicked += Quit;
            var volume = root.Q<Slider>("volume");
            volume.SetValueWithoutNotify(GuildSession.Volume);
            volume.RegisterValueChangedCallback(e => {
                AudioListener.volume = e.newValue;
                PlayerPrefs.SetFloat(GuildSession.VolumeKey, e.newValue);
                PlayerPrefs.Save();
            });
            var names = root.Q<Toggle>("names");
            names.SetValueWithoutNotify(GuildSession.Labels);
            names.RegisterValueChangedCallback(e => {
                PlayerPrefs.SetInt(GuildSession.NamesKey, e.newValue ? 1 : 0);
                PlayerPrefs.Save();
            });
            root.Q<Button>("new-game").Focus();
        }

        void Show(string active, string focus)
        {
            foreach (string page in new[] { "main-actions", "settings", "confirm" })
                root.Q(page).EnableInClassList("hidden", page != active);
            root.Q(focus).Focus();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
