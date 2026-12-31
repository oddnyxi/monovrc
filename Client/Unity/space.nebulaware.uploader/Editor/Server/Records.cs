// SPDX-License-Identifier: GPL-3.0-only
#pragma warning disable 0649
using System;

namespace Nebulaware.Uploader
{
    [Serializable] internal class ErrorAnswer { public ErrorBody error; }
    [Serializable] internal class ErrorBody { public string message; }

    [Serializable] internal class Account { public string id; public string displayName; }

    [Serializable]
    internal class Limits
    {
        public long usedBytes;
        public long maxBytes;
        public long maxAvatarBytes;
        public long maxWorldBytes;
        public bool allowed;
        public string unityVersion;
    }

    [Serializable] internal class FileRecord { public string id; public FileVersion[] versions; }
    [Serializable] internal class FileVersion { public FilePart file; }
    [Serializable] internal class FilePart { public string url; }
    [Serializable] internal class UploadLink { public string url; }

    [Serializable]
    internal class ContentRecord
    {
        public string id;
        public string name;
        public string description;
        public string authorId;
        public string imageUrl;
        public string releaseStatus;
        public int capacity;
    }
}
