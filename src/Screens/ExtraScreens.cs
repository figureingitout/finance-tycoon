using System.Runtime.CompilerServices;
using System.Threading.Tasks;

[assembly: InternalsVisibleTo("Tycoon.AdminTools")]
[assembly: InternalsVisibleTo("Tycoon.Tests")]

namespace Tycoon.Screens
{
    /// <summary>
    /// Screens that only some builds have, such as the owner's menu in test builds. Without them there is no way in, and
    /// nothing about them is in the app.
    /// </summary>
    public abstract class ExtraScreens
    {
        /// <summary>The name of its first screen. The names of all its screens begin with this.</summary>
        internal abstract string Name { get; }
        internal abstract string Title { get; }
        internal abstract string Detail { get; }

        /// <summary>Called when another run is opened.</summary>
        internal abstract void Reset();

        /// <summary>False if it has no such screen.</summary>
        internal abstract Task<bool> AddAsync(ScreenKit kit, Page page, string name, string about);
    }
}
