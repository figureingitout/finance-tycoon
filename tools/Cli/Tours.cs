using System.Threading.Tasks;
using Tycoon.Screens;

namespace Tycoon.Cli
{
    internal static class Tours
    {
        /// <summary>The page itself. A big moment would lie over it, so it is seen first.</summary>
        public static async Task<AppFrame> PageAsync(this AppScreens app)
        {
            AppFrame frame = await app.BuildAsync();
            while (frame.Moment != null)
            {
                await frame.Moment.Done.Run();
                frame = await app.BuildAsync();
            }
            return frame;
        }
    }
}
