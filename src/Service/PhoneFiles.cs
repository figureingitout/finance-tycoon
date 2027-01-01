namespace Tycoon.Service
{
    /// <summary>
    /// Hands files to the player and takes them in, on phones where no other app can look into the game's own folder.
    /// The iPhone does not need this, because its Files app shows that folder.
    /// </summary>
    public interface IPhoneFiles
    {
        /// <summary>Puts a copy of a file where the player finds it.</summary>
        /// <returns>False if that did not work.</returns>
        bool HandOver(string path);

        /// <summary>Lets the player pick a file. The phone puts a copy of it into the game's own folder a little later.</summary>
        void Pick();
    }
}
