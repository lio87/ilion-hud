using System;
using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.AppService;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;
using IlionHud.Widget.Services;

namespace IlionHud.Widget
{
    /// <summary>
    /// One process can host one or more Game Bar widgets. This app hosts exactly one, so the
    /// launch activation creates the widget once and keeps it.
    /// </summary>
    public sealed partial class App : Application
    {
        public const string WidgetExtensionId = "IlionHud";

        private XboxGameBarWidget _widget;

        public static XboxGameBarWidget CurrentWidget { get; private set; }

        public App()
        {
            InitializeComponent();
            Suspending += OnSuspending;
        }

        protected override void OnActivated(IActivatedEventArgs args)
        {
            XboxGameBarWidgetActivatedEventArgs widgetArgs = null;

            if (args.Kind == ActivationKind.Protocol)
            {
                var protocolArgs = args as IProtocolActivatedEventArgs;
                if (protocolArgs != null && protocolArgs.Uri.Scheme.Equals("ms-gamebarwidget", StringComparison.OrdinalIgnoreCase))
                    widgetArgs = args as XboxGameBarWidgetActivatedEventArgs;
            }

            if (widgetArgs == null) return;

            if (!widgetArgs.IsLaunchActivation)
            {
                // A later activation from Game Bar for the widget we already created. Nothing to do:
                // this widget has no widget-to-widget commands.
                return;
            }

            if (!string.Equals(widgetArgs.AppExtensionId, WidgetExtensionId, StringComparison.Ordinal))
                return;

            var rootFrame = new Frame();
            rootFrame.NavigationFailed += OnNavigationFailed;
            Window.Current.Content = rootFrame;

            _widget = new XboxGameBarWidget(widgetArgs, Window.Current.CoreWindow, rootFrame);
            CurrentWidget = _widget;

            rootFrame.Navigate(typeof(MainPage), _widget);
            Window.Current.Closed += OnWindowClosed;
            Window.Current.Activate();
        }

        /// <summary>The widget owns the app service; the full-trust host connects to it.</summary>
        protected override void OnBackgroundActivated(BackgroundActivatedEventArgs args)
        {
            var deferral = args.TaskInstance.GetDeferral();
            try
            {
                var details = args.TaskInstance.TriggerDetails as AppServiceTriggerDetails;
                if (details != null && details.Name == IlionHud.Contract.Protocol.ServiceName)
                    HostBridge.Current.Attach(details.AppServiceConnection);
            }
            finally
            {
                deferral.Complete();
            }
        }

        private void OnWindowClosed(object sender, Windows.UI.Core.CoreWindowEventArgs e)
        {
            _widget = null;
            CurrentWidget = null;
            Window.Current.Closed -= OnWindowClosed;
        }

        private void OnNavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            throw new Exception("Failed to load the HUD page: " + e.SourcePageType.FullName);
        }

        private void OnSuspending(object sender, SuspendingEventArgs e)
        {
            var deferral = e.SuspendingOperation.GetDeferral();
            HostBridge.Current.Detach();
            deferral.Complete();
        }
    }
}
