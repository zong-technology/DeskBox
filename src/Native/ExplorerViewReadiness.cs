namespace DeskBox.Native
{
    // Explorer may publish the replacement list view before its parent is visible.
    // Only a previously held desktop can wait for a new shell process to finish starting.
    internal sealed class ExplorerViewReadiness
    {
        private uint heldShell, releasedShell;
        private bool replacement, visiblePreviously;
        private long expires;

        internal bool Pending { get; private set; }

        internal void NewView(uint shell, long now)
        {
            Pending = shell != 0 && shell != releasedShell;
            replacement = heldShell != 0 && shell != heldShell;
            visiblePreviously = false;
            expires = now + 5000;
        }

        internal bool Observe(bool visible, bool? showIcons, long now)
        {
            if (!Pending) return false;
            if (showIcons != true || now > expires)
            {
                Pending = false;
                return false;
            }
            if (replacement && (!visible || !visiblePreviously))
            {
                visiblePreviously = visible;
                return false;
            }
            // An original view gets one chance only. Never revisit a pre-hidden view.
            Pending = false;
            return visible;
        }

        internal void Acquired(uint shell) { heldShell = shell; }

        internal void Released(uint shell)
        {
            heldShell = 0;
            releasedShell = shell;
            Pending = false;
        }
    }
}
