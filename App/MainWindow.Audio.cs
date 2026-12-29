using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DjiMic;

public sealed partial class MainWindow
{
    private readonly TestAudio testAudio = new();
    private readonly MicTest micTest;
    private Task audioTask = Task.CompletedTask;
    private AudioDevices? devices;
    private bool scanning, updatingChoices, scanFailed;
    private string? inputId;
    private bool ChoosingDevice => RecordingChoice.IsDropDownOpen || PlaybackChoice.IsDropDownOpen;
    private long nextScan;

    private bool TestVisible => showTest && !lifetime.Exiting && !lifetime.Hidden &&
        AppWindow.IsVisible && !IsIconic(hwnd);

    private void RefreshAudio()
    {
        if (!scanning && Environment.TickCount64 >= nextScan && !ChoosingDevice)
            ScanAudio();
        RenderTest();
    }

    private async void ScanAudio()
    {
        scanning = true;
        AudioDevices? found = null;
        try { found = await Task.Run(testAudio.Enumerate); }
        catch (Exception) { /* Retry when Windows Audio becomes available. */ }
        scanning = false;
        if (!TestVisible || ChoosingDevice) return;
        nextScan = Environment.TickCount64 + 2000;
        scanFailed = found == null;
        var previous = devices;
        devices = found;
        if (found != null)
        {
            updatingChoices = true;
            if (previous == null || !previous.Inputs.SequenceEqual(found.Inputs))
            {
                inputId ??= found.ResolveInput(null)?.Id;
                FillChoices(RecordingChoice, found.Inputs, inputId, false);
            }
            if (previous == null || !previous.Outputs.SequenceEqual(found.Outputs))
                FillChoices(PlaybackChoice, found.Outputs, micTest.OutputId, true);
            updatingChoices = false;
        }
        RenderTest();
    }

    private static void FillChoices(ComboBox choice, AudioEndpoint[] endpoints, string? id, bool systemDefault)
    {
        var labels = new List<string>();
        if (systemDefault) labels.Add("System default");
        int index = systemDefault && id == null ? 0 : -1;
        foreach (var endpoint in endpoints)
        {
            if (endpoint.Id == id) index = labels.Count;
            string name = endpoint.Name;
            for (int n = 2; labels.Contains(name); n++) name = $"{endpoint.Name} ({n})";
            labels.Add(name);
        }
        choice.PlaceholderText = id == null ? "Select a microphone" : "Unavailable";
        choice.ItemsSource = labels;
        choice.SelectedIndex = index;
    }

    private void InputChanged(object sender, SelectionChangedEventArgs args)
    {
        if (updatingChoices || devices == null || micTest.Busy) return;
        int index = RecordingChoice.SelectedIndex;
        if (index < 0 || index >= devices.Inputs.Length) return;
        inputId = devices.Inputs[index].Id;
        RenderTest();
    }

    private void OutputChanged(object sender, SelectionChangedEventArgs args)
    {
        if (updatingChoices || devices == null) return;
        int index = PlaybackChoice.SelectedIndex;
        if (index < 0 || index > devices.Outputs.Length) return;
        micTest.OutputId = index == 0 ? null : devices.Outputs[index - 1].Id;
        RenderTest();
    }

    private void StartClicked(object sender, RoutedEventArgs args)
    {
        if (TestVisible && !micTest.Busy && inputId != null && devices?.ResolveInput(inputId) != null)
            audioTask = micTest.StartAsync(inputId);
        RenderTest();
    }

    private void StopClicked(object sender, RoutedEventArgs args)
    {
        micTest.StopRecording();
        RenderTest();
    }

    private void PlayClicked(object sender, RoutedEventArgs args)
    {
        if (TestVisible && !micTest.Busy && devices?.Resolve(micTest.OutputId) != null)
            audioTask = micTest.PlayAsync();
        RenderTest();
    }

    private void StopPlaybackClicked(object sender, RoutedEventArgs args)
    {
        micTest.StopPlayback();
        RenderTest();
    }

    private void RenderTest()
    {
        var phase = micTest.Phase;
        bool recording = phase == TestPhase.Recording;
        bool playing = phase == TestPhase.Playing;
        bool output = devices?.Resolve(micTest.OutputId) != null;
        RecordingChoice.IsEnabled = devices?.Inputs.Length > 0 && !micTest.Busy;
        PlaybackChoice.IsEnabled = devices != null && (!micTest.Busy || recording);
        StartTest.Visibility = recording ? Visibility.Collapsed : Visibility.Visible;
        StartTest.IsEnabled = !micTest.Busy && inputId != null && devices?.ResolveInput(inputId) != null;
        StopTest.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        PlayTest.Visibility = playing ? Visibility.Collapsed : Visibility.Visible;
        PlayTest.IsEnabled = !micTest.Busy && micTest.HasClip && output;
        StopPlayback.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        string status = scanFailed ? "Audio devices unavailable."
            : devices != null && !output ? "Select an available playback device."
            : micTest.Error ?? "";
        if (TestStatus.Text != status) TestStatus.Text = status;
        var (elapsed, total) = micTest.Progress;
        double fraction = total > 0 ? elapsed / total : 0;
        if (TestProgress.Value != fraction) TestProgress.Value = fraction;
        string time = $"0:{(int)elapsed:00} / 0:{Math.Max(1, (int)Math.Round(total)):00}";
        if (Duration.Text != time) Duration.Text = time;
    }
}
