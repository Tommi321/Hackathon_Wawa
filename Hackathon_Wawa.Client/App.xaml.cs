namespace Hackathon_Wawa.Client
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            return new Window(new MainPage()) { Title = "Hackathon_Wawa.Client" };
        }
    }
}
