using System;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Tycoon.Service;
using UnityEngine.Networking;

namespace Tycoon.App
{
    /// <summary>
    /// Sends the player's notes to the game's own table. The key below is meant to be public: with it, a note can only
    /// be added. Nobody can read, change or delete notes with it.
    /// </summary>
    internal sealed class PhoneMail : IFeedbackSender
    {
        private const string Tables = "https://xysxvehorhzhcdvpwfhq.supabase.co/rest/v1/", Address = Tables + "game_feedback", Requests = Tables + "game_report_requests";
        private const string PublicKey = "sb_publishable_JD_CQKIGLWYas3qpVZmKeA_8CH4M4mw";
        private const int LongestSeconds = 20;

        public Task<int> SendAsync(string json)
        {
            var done = new TaskCompletionSource<int>();
            var request = new UnityWebRequest(Address, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)) { contentType = "application/json" }, downloadHandler = new DownloadHandlerBuffer(), timeout = LongestSeconds,
            };
            request.SetRequestHeader("apikey", PublicKey);
            request.SetRequestHeader("Prefer", "return=minimal");
            request.SendWebRequest().completed += _ =>
            {
                int status = (int)request.responseCode;
                request.Dispose();
                done.TrySetResult(status);
            };
            return done.Task;
        }

        /// <summary>The number of the newest request for a report from the last three days, or 0. Nothing about the phone or the player is sent along.</summary>
        public static Task<long> NewestRequestAsync()
        {
            var done = new TaskCompletionSource<long>();
            string since = DateTime.UtcNow.AddDays(-3).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            UnityWebRequest request = UnityWebRequest.Get(Requests + "?select=id&order=id.desc&limit=1&asked_at=gt." + since);
            request.timeout = LongestSeconds;
            request.SetRequestHeader("apikey", PublicKey);
            request.SetRequestHeader("Accept", "text/csv");
            request.SendWebRequest().completed += _ =>
            {
                // The answer is one word, "id", and below it the number, if there is one.
                string[] lines = request.responseCode == 200 ? (request.downloadHandler.text ?? "").Split('\n') : Array.Empty<string>();
                request.Dispose();
                done.TrySetResult(lines.Length > 1 && long.TryParse(lines[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : 0);
            };
            return done.Task;
        }
    }
}
