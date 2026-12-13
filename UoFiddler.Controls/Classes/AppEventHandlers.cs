/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

namespace UoFiddler.Controls.Classes
{
    // The handler types of the AppEvents events.

    public delegate void MapDiffChangeHandler();

    public delegate void MapNameChangeHandler();

    public delegate void MapSizeChangeHandler();

    public delegate void FilePathChangeHandler();

    public delegate void MapsReloadingHandler();

    public delegate void MultiChangeHandler(object sender, int id);

    public delegate void HueChangeHandler();

    public delegate void ItemChangeHandler(object sender, int id);

    public delegate void LandTileChangeHandler(object sender, int id);

    public delegate void TextureChangeHandler(object sender, int id);

    public delegate void GumpChangeHandler(object sender, int id);

    public delegate void TileDataChangeHandler(object sender, int id);

    public delegate void AlwaysOnTopChangeHandler(bool value);

    public delegate void ProgressChangeHandler();

    public delegate void PreviewBackgroundColorChangeHandler();
}
