using CyberPDF.UI.Services;
using Xunit;

namespace CyberPDF.Tests;

public sealed class WindowsNotificationAreaTests
{
    [Theory]
    [InlineData("Select which icons appear on the taskbar", true)]
    [InlineData("Seleccionar los iconos que aparecerán en la barra de tareas", true)]
    [InlineData("Seleccionar qué iconos aparecen en la barra de tareas", true)]
    [InlineData("Sélectionner les icônes qui s'affichent dans la barre des tâches", true)]
    [InlineData("Symbole in der Taskleiste auswählen", true)]
    [InlineData("Seleziona le icone da visualizzare sulla barra delle applicazioni", true)]
    [InlineData("Selecione os ícones que aparecem na barra de tarefas", true)]
    [InlineData("Lock the taskbar", false)]
    public void IsIconListLink_MatchesSupportedLocales(string label, bool expected)
    {
        Assert.Equal(expected, WindowsNotificationArea.IsIconListLink(label));
    }

    [Theory]
    [InlineData("Always show all icons in the notification area", true)]
    [InlineData("Mostrar siempre todos los iconos en el área de notificación", true)]
    [InlineData("Toujours afficher toutes les icônes dans la zone de notification", true)]
    [InlineData("Immer alle Symbole im Infobereich anzeigen", true)]
    [InlineData("Mostra sempre tutte le icone nell'area di notifica", true)]
    [InlineData("Sempre mostrar todos os ícones na área de notificação", true)]
    [InlineData("Taskbar settings", false)]
    public void IsIconListPage_MatchesSupportedLocales(string label, bool expected)
    {
        Assert.Equal(expected, WindowsNotificationArea.IsIconListPage(label));
    }

    [Theory]
    [InlineData("Settings", true)]
    [InlineData("Configuración", true)]
    [InlineData("Einstellungen", true)]
    [InlineData("Paramètres", true)]
    [InlineData("Impostazioni", true)]
    [InlineData("Configurações", true)]
    [InlineData("CyberPDF", false)]
    public void IsSettingsWindowTitle_MatchesSupportedLocales(string title, bool expected)
    {
        Assert.Equal(expected, WindowsNotificationArea.IsSettingsWindowTitle(title));
    }

    [Fact]
    public void TryReadElementNameForTest_ReadsWinFormsHandleViaComUia()
    {
        string? observedName = null;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                using var form = new Form
                {
                    Text = "CyberPDF UIA Probe",
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(120, 80),
                };
                form.CreateControl();
                observedName = WindowsNotificationArea.TryReadElementNameForTest(form.Handle);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(10));

        Assert.Null(failure);
        Assert.Equal("CyberPDF UIA Probe", observedName);
    }
}
