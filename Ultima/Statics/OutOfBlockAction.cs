// /***************************************************************************
//  *
//  * $Author: Turley
//  *
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/


namespace Ultima.Statics
{
    /// <summary>
    /// What to do with a static whose in-block offset is outside the 0..7 range the format allows.
    /// The client masks these with &amp; 7 when reading, so they show up in the wrong cell.
    /// </summary>
    public enum OutOfBlockAction
    {
        Drop,
        Mask,
        Keep
    }
}