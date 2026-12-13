using static DataConst;

namespace NijiiroScoreMod;

internal static class ScoreOptionText
{
    internal static (string Name, string Description, FontType Font) ForLanguage(LanguageType language) =>
        language switch
        {
            LanguageType.Japanese => ("ニジイロ", "ニジイロ版（アーケード）の配点方式", FontType.Japanese),
            LanguageType.ChineseT => ("虹色", "虹色版街機的計分方式", FontType.ChineseT),
            LanguageType.ChineseS => ("虹色", "虹色版街机的计分方式", FontType.ChineseS),
            LanguageType.Korean => ("니지이로", "니지이로 아케이드 버전 배점 방식", FontType.Korean),
            LanguageType.French => ("Nijiiro", "Système de score de la version arcade Nijiiro", FontType.EFIGS),
            LanguageType.Italian => ("Nijiiro", "Sistema di punteggio della versione arcade Nijiiro", FontType.EFIGS),
            LanguageType.German => ("Nijiiro", "Punktesystem der Arcade-Version Nijiiro", FontType.EFIGS),
            LanguageType.Spanish => ("Nijiiro", "Sistema de puntuación de la versión arcade Nijiiro", FontType.EFIGS),
            _ => ("Nijiiro", "Nijiiro arcade version scoring method", FontType.EFIGS)
        };
}
