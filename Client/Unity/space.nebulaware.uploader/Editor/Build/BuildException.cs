// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace Nebulaware.Uploader
{
    internal sealed class BuildException : Exception
    {
        public BuildException(string message) : base(message) { }
    }
}
