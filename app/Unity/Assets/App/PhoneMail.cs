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
        private const string Address = "https://xysxvehorhzhcdvpwfhq.supabase.co/rest/v1/game_feedback";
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
    }
}
