namespace Ultima.Windows
{
    public class WindowProcessStream : ProcessStream
    {
        private ClientWindowHandle _window;
        private int _processId;

        public ClientWindowHandle Window { get { return _window; } set { _window = value; } }

        public WindowProcessStream(ClientWindowHandle window)
        {
            _window = window;
            _processId = 0;
        }

        public override int ProcessID
        {
            get
            {
                if (NativeMethods.IsWindow(_window) != 0 && _processId != 0)
                {
                    return _processId;
                }

                NativeMethods.GetWindowThreadProcessId(_window, out _processId);

                return _processId;
            }
        }
    }
}