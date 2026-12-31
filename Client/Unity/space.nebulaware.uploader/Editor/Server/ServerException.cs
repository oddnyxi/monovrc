// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Net;
using UnityEngine;

namespace Nebulaware.Uploader
{
    internal sealed class ServerException : Exception
    {
        public int Status { get; }

        private ServerException(int status, string message) : base(message) => Status = status;

        public static ServerException From(WebException e)
        {
            if (!(e.Response is HttpWebResponse response))
            {
                return new ServerException(0, "The server could not be reached: " + e.Message);
            }
            using (response)
            using (var reader = new StreamReader(response.GetResponseStream()))
            {
                int status = (int)response.StatusCode;
                return new ServerException(status, Reason(reader.ReadToEnd()) ?? $"The server answered with error {status}.");
            }
        }

        private static string Reason(string body)
        {
            try
            {
                string message = JsonUtility.FromJson<ErrorAnswer>(body)?.error?.message;
                return string.IsNullOrEmpty(message) ? null : message;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
