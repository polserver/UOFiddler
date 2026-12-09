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
    /// Byte pattern written for a block that ends up with no statics.
    /// </summary>
    public enum EmptyBlockStyle
    {
        /// <summary>lookup/length/extra all -1, as shipped by the client and written by UOFiddler today.</summary>
        NegativeOne,

        /// <summary>lookup -1, length 0, extra 0.</summary>
        Zero
    }
}