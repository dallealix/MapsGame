using System;
using UnityEngine;

namespace MapsGame
{
    /// <summary>
    /// Langue de l'interface (anglais par défaut, français en option), mémorisée entre les parties.
    /// Usage : Loc.T("English text", "Texte français").
    /// </summary>
    public static class Loc
    {
        public enum Lang { English, French }

        const string PrefKey = "language";
        static Lang? current;

        public static Lang Current
        {
            get
            {
                if (current == null) current = PlayerPrefs.GetString(PrefKey, "en") == "fr" ? Lang.French : Lang.English;
                return current.Value;
            }
            set
            {
                current = value;
                PlayerPrefs.SetString(PrefKey, value == Lang.French ? "fr" : "en");
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool IsFrench => Current == Lang.French;

        public static event Action Changed;

        public static string T(string english, string french) =>
            IsFrench || string.IsNullOrEmpty(english) ? french : english;

        public static void Toggle() => Current = IsFrench ? Lang.English : Lang.French;

        /// <summary>Libellé du bouton de changement de langue.</summary>
        public static string ToggleLabel => IsFrench ? "Language: Français" : "Language: English";
    }
}
