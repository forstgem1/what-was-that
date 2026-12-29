using System.Globalization;
namespace WhatWasThat;

/// Two languages, side by side: T("по-русски", "in English").
static class L
{
    public static bool Ru = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is "ru" or "uk" or "be";
    public static string T(string ru, string en) => Ru ? ru : en;
    public static string App => T("Что это было?", "What Was That?");
    public static string Site => T("https://iluvra.com", "https://iluvra.com/en");
}
