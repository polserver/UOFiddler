/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using Ultima.Multis;

namespace UoFiddler.Plugin.MultiEditor.UI
{
    /// <summary>
    /// One row of the pick list: a client multi (with id) or one multi inside a container file. The components
    /// can be read on first use, so that listing a client's multis does not parse every one of them.
    /// </summary>
    internal sealed class MultiPickEntry
    {
        private Func<MultiComponentList> _load;
        private MultiComponentList _components;
        private readonly bool _readOnDemand;

        public MultiPickEntry(int? id, string name, string source, MultiComponentList components)
        {
            Id = id;
            Name = name;
            Source = source;
            _components = components ?? MultiComponentList.Empty;
        }

        /// <param name="load">Reads the components when they are first asked for; on the UI thread.</param>
        public MultiPickEntry(int? id, string name, string source, Func<MultiComponentList> load)
        {
            ArgumentNullException.ThrowIfNull(load);

            Id = id;
            Name = name;
            Source = source;
            _load = load;
            _readOnDemand = true;
        }

        public int? Id { get; }

        public string Name { get; }

        public string Source { get; }

        /// <summary>The multi's components; <see cref="MultiComponentList.Empty"/> when it could not be read.</summary>
        public MultiComponentList Components
        {
            get
            {
                if (_components == null)
                {
                    _components = _load() ?? MultiComponentList.Empty;
                    _load = null;
                }

                return _components;
            }
        }

        /// <summary>
        /// False for a multi read on demand whose components could not be read; reads them when not read yet.
        /// Rows given their components up front are always readable.
        /// </summary>
        public bool IsReadable => !_readOnDemand || Components != MultiComponentList.Empty;
    }
}
