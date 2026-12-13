using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace DeskBox.UI
{
    internal sealed class EvidenceTextCell : DataGridViewTextBoxCell
    {
        private string measuredText, displayText;
        private Font measuredFont;
        private int measuredWidth;

        protected override object GetFormattedValue(object value, int rowIndex, ref DataGridViewCellStyle style,
            TypeConverter valueConverter, TypeConverter formattedConverter, DataGridViewDataErrorContexts context)
        {
            var result = base.GetFormattedValue(value, rowIndex, ref style, valueConverter, formattedConverter, context);
            var text = result as string;
            if (string.IsNullOrEmpty(text) || OwningColumn == null ||
                (context & DataGridViewDataErrorContexts.ClipboardContent) != 0) return result;
            int width = OwningColumn.Width - style.Padding.Horizontal - 6;
            var font = style.Font ?? Control.DefaultFont;
            if (text != measuredText || font != measuredFont || width != measuredWidth)
            {
                displayText = WrapIdentifier(text, font, width);
                measuredText = text;
                measuredFont = font;
                measuredWidth = width;
            }
            return displayText;
        }

        private static string WrapIdentifier(string text, Font font, int width)
        {
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            if (TextRenderer.MeasureText(text, font, Size.Empty, flags).Width <= width) return text;
            var offsets = StringInfo.ParseCombiningCharacters(text);
            // Keep an identifying suffix such as "annotated.png" on one line when it fits.
            int suffix = text.LastIndexOf('.');
            if (suffix > 0)
            {
                int word = text.LastIndexOfAny(new[] { '-', '_', ' ' }, suffix - 1) + 1;
                if (word > 0 && TextRenderer.MeasureText(text.Substring(word), font, Size.Empty, flags).Width <= width)
                    suffix = word;
                else if (TextRenderer.MeasureText(text.Substring(suffix), font, Size.Empty, flags).Width > width)
                    suffix = -1;
                if (suffix > 0) suffix = Array.BinarySearch(offsets, suffix);
            }
            var wrapped = new StringBuilder(text.Length);
            for (int start = 0; start < offsets.Length;)
            {
                int end = start + 1, limit = offsets.Length;
                while (end < limit)
                {
                    int mid = (end + limit + 1) / 2;
                    int stop = mid == offsets.Length ? text.Length : offsets[mid];
                    var part = text.Substring(offsets[start], stop - offsets[start]);
                    if (TextRenderer.MeasureText(part, font, Size.Empty, flags).Width <= width) end = mid;
                    else limit = mid - 1;
                }
                if (start < suffix && suffix < end && end < offsets.Length) end = suffix;
                if (start > 0) wrapped.AppendLine();
                wrapped.Append(text, offsets[start], (end == offsets.Length ? text.Length : offsets[end]) - offsets[start]);
                start = end;
            }
            return wrapped.ToString();
        }
    }
}
