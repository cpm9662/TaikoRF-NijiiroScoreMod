using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppInterop.Runtime.Runtime;
using Scripts.Common;
using Scripts.OutGame.Common;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

namespace NijiiroScoreMod;

// The generated managed DiffOption type cannot load on this RF build because its generic
// base has an incompatible enum constraint. Use the IL2CPP methods and field metadata directly.
internal static unsafe class ScoreOptionMenu
{
    private const string MenuNamespace = "Scripts.OutGame.SongSelect.DiffSetting";
    private const int ScoreRow = 2, Normal = 0, Shinuchi = 1, Nijiiro = 2;
    private static readonly List<INativeDetour> hooks = new();
    private static readonly Dictionary<(IntPtr, string), int> fieldOffsets = new();
    private static ConfigEntry<bool> enabled = null!;
    private static ManualLogSource log = null!;
    private static IntPtr menu, button, selection;
    private static IntPtr buttonHandle, selectionHandle;
    private static int originalCount;
    private static bool restoreSelection, renderingNijiiro, warned;
    private static readonly ScoreModeIcon modeIcon = new();
    private static MonoBehaviour? optionView;
    private static bool loggedIcon;
    private static DataConst.LanguageType? loggedLanguage;
    private static OpenAsync? originalOpen;
    private static ViewOpen? originalView;
    private static Horizontal? originalHorizontal;
    private static DisplayName? originalName;
    private static Description? originalDescription;
    private static Save? originalSave;
    private static Teardown? originalTeardown;

    // Unity's Windows x64 ABI returns this 16-byte UniTask through the first argument.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr OpenAsync(IntPtr result, IntPtr self, byte is2P, byte isCoop, byte shinuchi, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ViewOpen(IntPtr self, IntPtr model, IntPtr disposable, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Horizontal(IntPtr self, int direction, int player, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DisplayName(IntPtr self, IntPtr model, int index, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Description(IntPtr self, int row, int index, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Save(IntPtr self, byte is2P, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Teardown(IntPtr self, IntPtr method);

    internal static void Install(ConfigEntry<bool> option, ManualLogSource logger)
    {
        enabled = option;
        log = logger;
        try
        {
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("The menu hooks require the Windows x64 game.");
            Hook("DiffOption", "OpenAsync", 3, (OpenAsync)OnOpen, out originalOpen);
            Hook("UiDiffOption", "Open", 2, (ViewOpen)OnView, out originalView);
            Hook("DiffOption", "OnHorizontalInput", 2, (Horizontal)OnHorizontal, out originalHorizontal);
            Hook("UiDiffOptionButton", "OnSelectIndexChange", 2, (DisplayName)OnName, out originalName);
            Hook("UiDiffOption", "SetDescription", 2, (Description)OnDescription, out originalDescription);
            Hook("DiffOption", "Save", 1, (Save)OnSave, out originalSave);
            Hook("DiffOption", "Teardown", 0, (Teardown)OnTeardown, out originalTeardown);
            log.LogInfo("Nijiiro in-game Score menu hooks installed.");
        }
        catch (Exception error)
        {
            Release();
            log.LogWarning($"Could not install Nijiiro Score menu: {error.Message}");
        }
    }

    private static void Hook<T>(string type, string name, int arguments, T callback, out T? original)
        where T : Delegate
    {
        var klass = IL2CPP.GetIl2CppClass("Assembly-CSharp.dll", MenuNamespace, type);
        if (klass == IntPtr.Zero)
            throw new TypeLoadException(type);
        var method = IL2CPP.il2cpp_class_get_method_from_name(klass, name, arguments);
        if (method == IntPtr.Zero)
            throw new MissingMethodException(type, name);
        var wrapped = UnityVersionHandler.Wrap((Il2CppMethodInfo*)method);
        if (wrapped.MethodPointer == IntPtr.Zero)
            throw new MissingMethodException(type, name);
        hooks.Add(INativeDetour.CreateAndApply(wrapped.MethodPointer, callback, out T trampoline));
        original = trampoline;
    }

    internal static void Release()
    {
        ResetMenu();
        for (int index = hooks.Count - 1; index >= 0; index--)
            hooks[index].Dispose();
        hooks.Clear();
        fieldOffsets.Clear();
        modeIcon.Dispose();
    }

    private static IntPtr OnOpen(IntPtr result, IntPtr self, byte is2P, byte isCoop, byte shinuchi, IntPtr method)
    {
        try
        {
            ResetMenu();
            if (is2P == 0 && isCoop == 0 && ReadInt(self, "songSelectType") == 0)
            {
                menu = self;
                restoreSelection = true;
            }
        }
        catch (Exception error) { Warn(error); }
        return originalOpen!(result, self, is2P, isCoop, shinuchi, method);
    }

    private static void OnView(IntPtr self, IntPtr model, IntPtr disposable, IntPtr method)
    {
        originalView!(self, model, disposable, method);
        Configure(model);
        if (menu != IntPtr.Zero && model == menu)
        {
            try
            {
                optionView = new MonoBehaviour(self);
                InitializeIcons(self);
            }
            catch (Exception error) { Warn(error); }
        }
    }

    internal static void RefreshIconLayout()
    {
        var view = optionView;
        if (view is null || view.WasCollected || !view || !view.isActiveAndEnabled)
            return;

        try
        {
            if (!modeIcon.Align())
            {
                Configure(menu);
                InitializeIcons(view.Pointer);
            }
        }
        catch (Exception error) { Warn(error); }
    }

    private static void OnHorizontal(IntPtr self, int direction, int player, IntPtr method)
    {
        Configure(self);
        originalHorizontal!(self, direction, player, method);
    }

    private static void Configure(IntPtr model)
    {
        if (model == IntPtr.Zero || model != menu)
            return;
        try
        {
            if (button == IntPtr.Zero)
            {
                IntPtr listProperty = ReadPointer(model, "<ItemList>k__BackingField");
                IntPtr items = listProperty == IntPtr.Zero ? IntPtr.Zero : ReadPointer(listProperty, "value");
                if (items == IntPtr.Zero)
                    return;
                int count = ReadInt(items, "_size");
                for (int index = 0; index < count; index++)
                {
                    IntPtr item = InvokeIntArgument(items, "get_Item", index);
                    if (item == IntPtr.Zero || ReadInt(item, "<Value>k__BackingField") != ScoreRow)
                        continue;
                    IntPtr property = ReadPointer(item, "selectIndex");
                    if (property == IntPtr.Zero)
                        return;
                    originalCount = ReadInt(item, "maxContentCount");
                    buttonHandle = IL2CPP.il2cpp_gchandle_new(item, false);
                    selectionHandle = IL2CPP.il2cpp_gchandle_new(property, false);
                    button = item;
                    selection = property;
                    log.LogInfo("Added Nijiiro to the offline 1P Score menu.");
                    break;
                }
            }
            if (button == IntPtr.Zero)
                return;
            WriteInt(button, "maxContentCount", Nijiiro + 1);
            if (restoreSelection)
            {
                restoreSelection = false;
                if (enabled.Value)
                    InvokeIntArgument(selection, "set_Value", Nijiiro);
            }
        }
        catch (Exception error) { Warn(error); }
    }

    private static void OnName(IntPtr self, IntPtr model, int index, IntPtr method)
    {
        if (button == IntPtr.Zero || model != button)
        {
            originalName!(self, model, index, method);
            return;
        }

        bool show = index == Nijiiro;
        try { modeIcon.Restore(); }
        catch (Exception error) { Warn(error); }

        // RF publishes its description event inside this call using the substitute display index.
        renderingNijiiro = show;
        try { originalName!(self, model, show ? Shinuchi : index, method); }
        finally { renderingNijiiro = false; }
        try
        {
            if (show)
            {
                ApplyLocalizedText(self, "ContentText", description: false);
            }
        }
        catch (Exception error) { Warn(error); }
        try { RenderIcons(self, index); }
        catch (Exception error) { Warn(error); }
    }

    private static void InitializeIcons(IntPtr view)
    {
        if (button == IntPtr.Zero || selection == IntPtr.Zero)
            return;
        try
        {
            IntPtr buttons = ReadPointer(view, "Buttons");
            if (buttons == IntPtr.Zero)
                return;
            int count = ReadInt(buttons, "_size");
            for (int index = 0; index < count; index++)
            {
                IntPtr item = InvokeIntArgument(buttons, "get_Item", index);
                if (item == IntPtr.Zero || ReadPointer(item, "Model") != button)
                    continue;
                int selected = ReadInt(selection, "value");
                if (selected == Nijiiro)
                    ApplyLocalizedText(item, "ContentText", description: false);
                RenderIcons(item, selected);
                return;
            }
        }
        catch (Exception error) { Warn(error); }
    }

    private static void RenderIcons(IntPtr view, int selected)
    {
        IntPtr pointer = ReadPointer(view, "ContentIcons");
        if (pointer == IntPtr.Zero)
            return;
        var icons = new Il2CppReferenceArray<Image>(pointer);
        if (icons.Length <= Shinuchi || icons[Normal] == null || icons[Shinuchi] == null)
            return;
        float alpha = BitConverter.Int32BitsToSingle(ReadInt(view, "iconAlphaMin"));
        modeIcon.Render(icons[Normal], icons[Shinuchi], selected, alpha);
        if (!loggedIcon)
        {
            loggedIcon = true;
            log.LogInfo("Attached the Nijiiro Score option icon.");
        }
    }

    private static void OnDescription(IntPtr self, int row, int index, IntPtr method)
    {
        bool show = false;
        try
        {
            show = button != IntPtr.Zero && row == ScoreRow && (renderingNijiiro ||
                index == Nijiiro || (selection != IntPtr.Zero && ReadInt(selection, "value") == Nijiiro));
        }
        catch (Exception error) { Warn(error); }
        originalDescription!(self, row, show ? Normal : index, method);
        if (!show)
            return;
        try
        {
            ApplyLocalizedText(self, "descriptionText", description: true);
        }
        catch (Exception error) { Warn(error); }
    }

    private static void OnSave(IntPtr self, byte is2P, IntPtr method)
    {
        IntPtr scoreSelection = self == menu && is2P == 0 ? selection : IntPtr.Zero;
        SongScoreMode? mode = null;
        try
        {
            if (scoreSelection != IntPtr.Zero)
                mode = ReadInt(scoreSelection, "value") switch
                {
                    Normal => SongScoreMode.Normal,
                    Shinuchi => SongScoreMode.Shinuchi,
                    Nijiiro => SongScoreMode.Nijiiro,
                    _ => null
                };
            if (mode == SongScoreMode.Nijiiro)
                WriteInt(scoreSelection, "value", Normal);
        }
        catch (Exception error)
        {
            mode = null;
            Warn(error);
        }

        try
        {
            originalSave!(self, is2P, method);
            if (mode is { } savedMode)
            {
                enabled.Value = savedMode == SongScoreMode.Nijiiro;
                SongBoardRanks.Refresh(savedMode);
                SongCardRanks.Refresh();
                DifficultyBest.Refresh();
                log.LogInfo($"Saved score choice: {savedMode}.");
            }
        }
        catch (Exception error) { Warn(error); }
        finally
        {
            if (mode == SongScoreMode.Nijiiro && selection == scoreSelection)
            {
                try { WriteInt(scoreSelection, "value", Nijiiro); }
                catch (Exception error) { Warn(error); }
            }
        }
    }

    private static void OnTeardown(IntPtr self, IntPtr method)
    {
        if (self == menu)
            ResetMenu();
        originalTeardown!(self, method);
    }

    private static void ResetMenu()
    {
        optionView = null;
        loggedIcon = false;
        try
        {
            modeIcon.Detach();
            if (selection != IntPtr.Zero && ReadInt(selection, "value") == Nijiiro)
                WriteInt(selection, "value", Normal);
            if (button != IntPtr.Zero)
                WriteInt(button, "maxContentCount", originalCount);
        }
        catch (Exception error) { Warn(error); }
        finally
        {
            if (selectionHandle != IntPtr.Zero)
                IL2CPP.il2cpp_gchandle_free(selectionHandle);
            if (buttonHandle != IntPtr.Zero)
                IL2CPP.il2cpp_gchandle_free(buttonHandle);
            buttonHandle = selectionHandle = IntPtr.Zero;
            menu = button = selection = IntPtr.Zero;
            restoreSelection = renderingNijiiro = false;
        }
    }

    private static void ApplyLocalizedText(IntPtr view, string field, bool description)
    {
        var text = GetText(view, field);
        if (text is null || !text)
            return;

        IntPtr preset = ReadPointer(view, "localizeIconPreset");
        var language = ScoreOptionLanguage.Current(preset == IntPtr.Zero
            ? null : new LocalizeIconPreset(preset));
        if (language != loggedLanguage)
        {
            loggedLanguage = language;
            log.LogInfo($"Nijiiro Score option display language: {language}.");
        }
        var (name, detail, font) = ScoreOptionText.ForLanguage(language);
        string value = description ? detail : name;
        // SetTextRaw refreshes the font and material as well as switching away from RF's localization key.
        text.SetTextRaw(value, font);
        if (text.tmpro is { } label && label && label.text != value)
            label.text = value;
    }

    private static UiText? GetText(IntPtr obj, string field)
    {
        IntPtr pointer = ReadPointer(obj, field);
        return pointer == IntPtr.Zero ? null : new UiText(pointer);
    }

    private static int FieldOffset(IntPtr obj, string name)
    {
        if (obj == IntPtr.Zero)
            throw new ArgumentNullException(nameof(obj));
        var klass = IL2CPP.il2cpp_object_get_class(obj);
        var key = (klass, name);
        if (fieldOffsets.TryGetValue(key, out int offset))
            return offset;
        for (var current = klass; current != IntPtr.Zero; current = IL2CPP.il2cpp_class_get_parent(current))
        {
            var field = IL2CPP.il2cpp_class_get_field_from_name(current, name);
            if (field != IntPtr.Zero)
                return fieldOffsets[key] = checked((int)IL2CPP.il2cpp_field_get_offset(field));
        }
        throw new MissingFieldException(name);
    }

    private static int ReadInt(IntPtr obj, string field) => Marshal.ReadInt32(obj, FieldOffset(obj, field));
    private static IntPtr ReadPointer(IntPtr obj, string field) => Marshal.ReadIntPtr(obj, FieldOffset(obj, field));
    private static void WriteInt(IntPtr obj, string field, int value) =>
        Marshal.WriteInt32(obj, FieldOffset(obj, field), value);

    private static IntPtr InvokeIntArgument(IntPtr obj, string name, int value)
    {
        var method = IL2CPP.il2cpp_class_get_method_from_name(IL2CPP.il2cpp_object_get_class(obj), name, 1);
        if (method == IntPtr.Zero)
            throw new MissingMethodException(name);
        void* argument = &value;
        IntPtr exception = IntPtr.Zero;
        var result = IL2CPP.il2cpp_runtime_invoke(method, obj, &argument, ref exception);
        Il2CppInterop.Runtime.Il2CppException.RaiseExceptionIfNecessary(exception);
        return result;
    }

    private static void Warn(Exception error)
    {
        if (warned)
            return;
        warned = true;
        log.LogWarning($"Nijiiro Score menu: {error.Message}");
    }
}

public sealed class ScoreIconLayoutWatcher : MonoBehaviour
{
    public ScoreIconLayoutWatcher(IntPtr ptr) : base(ptr) { }

    public void LateUpdate() => ScoreOptionMenu.RefreshIconLayout();
}
