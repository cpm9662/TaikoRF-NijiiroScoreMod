using HarmonyLib;
using Scripts.OutGame.Common;

namespace NijiiroScoreMod;

internal static class ScoreOptionLanguage
{
    private static IntPtr wordTable;
    private static DataConst.LanguageType wordTableLanguage;

    [HarmonyPatch(typeof(WordDataInterface), nameof(WordDataInterface.ChangeLanguage), typeof(string))]
    private static class TrackLoadedLanguage
    {
        private static void Postfix(WordDataInterface __instance, string __0)
        {
            if (string.IsNullOrEmpty(__0))
                return;

            wordTableLanguage = SelectLanguage.GetLanguageType(__0);
            wordTable = __instance.Pointer;
        }
    }

    internal static DataConst.LanguageType Current(LocalizeIconPreset? preset)
    {
        // WordDataManager.GetLanguageType reads the saved option, which can lag behind the loaded word table.
        var data = TaikoSingletonMonoBehaviour<CommonObjects>.Instance?.MyDataManager?.WordData;
        if (data is not null && data.Pointer == wordTable)
            return wordTableLanguage;

        return preset ? preset!.language : DataConst.LanguageType.English;
    }
}
