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

using System;
using System.Windows.Forms;
using Ultima.Windows;

namespace UoFiddler.Plugin.ExamplePlugin.UserControls
{
    public partial class ExampleControl : UserControl
    {
        private readonly IGameClientProcess _gameClient;

        public ExampleControl(IGameClientProcess gameClient)
        {
            ArgumentNullException.ThrowIfNull(gameClient);

            _gameClient = gameClient;
            InitializeComponent();
        }

        private void OnClickSayHello(object sender, EventArgs e)
        {
            if (_gameClient.Running)
            {
                _gameClient.SendText("Hello World... I am an example plugIn form.");
            }
            else
            {
                MessageBox.Show("UO client is not running so I will say hello here. Hi!");
            }
        }
    }
}
