// SPDX-License-Identifier: GPL-3.0-only
using System.Text;

namespace Nebulaware.Uploader
{
    internal sealed class JsonText
    {
        private readonly StringBuilder _text = new StringBuilder("{");

        public JsonText Add(string name, string value)
        {
            if (value == null) return this;
            Name(name);
            Quote(value);
            return this;
        }

        public JsonText Add(string name, long value)
        {
            Name(name);
            _text.Append(value);
            return this;
        }

        public override string ToString() => _text + "}";

        private void Name(string name)
        {
            if (_text.Length > 1) _text.Append(',');
            Quote(name);
            _text.Append(':');
        }

        private void Quote(string value)
        {
            _text.Append('"');
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') _text.Append('\\').Append(c);
                else if (c < ' ') _text.Append("\\u").Append(((int)c).ToString("x4"));
                else _text.Append(c);
            }
            _text.Append('"');
        }
    }
}
