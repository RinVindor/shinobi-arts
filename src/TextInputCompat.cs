using System.Linq;
using System.Reflection;

namespace ShinobiArts
{
    /// <summary>
    /// Sets a GUI text input's value through its SetValue(string, bool) overload. The method is found by
    /// reflection because its signature is not the same in every supported game version.
    /// </summary>
    public static class TextInputCompat
    {
        // Q14: GuiElementTextInput.SetValue(string text, bool setCaretPosToEnd), looked up once; null when the game lacks it.
        private static MethodInfo setValue;

        public static void Set(object textElement, string text)
        {
            if (textElement == null)
            {
                return;
            }
            if ((object)setValue == null)
            {
                setValue = textElement.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public).FirstOrDefault((MethodInfo m) => m.Name == "SetValue" && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType == typeof(string) && m.GetParameters()[1].ParameterType == typeof(bool));
            }
            setValue?.Invoke(textElement, new object[2] { text, true });
        }
    }
}
