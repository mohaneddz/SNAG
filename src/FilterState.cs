using System;
using System.Collections.Generic;

namespace SmartClipboard
{
    /// <summary>The user's own collections, shown as icons next to the heading instead of among the categories.</summary>
    [Flags]
    internal enum Shelves { None = 0, Starred = 1, Recent = 2, Custom = 4 }

    /// <summary>What one tab is filtered to: any number of categories, narrowed to any number of shelves.</summary>
    internal sealed class FilterState
    {
        /// <summary>Picked category indexes. Index 0 is "All" and is never stored: nothing picked means everything.</summary>
        public readonly SortedSet<int> Picks = new SortedSet<int>();
        public Shelves Shelves;

        public bool IsEmpty { get { return Picks.Count == 0 && Shelves == Shelves.None; } }

        public bool IsPicked(int index) { return index == 0 ? Picks.Count == 0 : Picks.Contains(index); }

        public bool Has(Shelves shelf) { return (Shelves & shelf) != 0; }

        /// <summary>Adds or removes a category. Picking "All", or every category one by one, clears the picks.</summary>
        public void Toggle(int index, int labelCount)
        {
            if (index == 0) { Picks.Clear(); return; }
            if (!Picks.Remove(index)) Picks.Add(index);
            if (Picks.Count == labelCount - 1) Picks.Clear();
        }

        public void PickOnly(int index)
        {
            Picks.Clear();
            if (index > 0) Picks.Add(index);
        }
    }
}
