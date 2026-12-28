// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Factory.Shared.Circuits;
using Robust.Shared.Reflection;
using Robust.Shared.Sandboxing;

// Arcane-Start
using System.Globalization;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Factory.Client.Circuits.UI;

public sealed partial class CircuitEditorWindow
{
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private ISandboxHelper _sandbox = default!;

    private GatePickerWindow? _constWindow;
    private SwkFieldWindow? _swkPicker; // Arcane

    private void SetupPicker()
    {
        OnClose += () => _constWindow?.Close();
        OnClose += () => _swkPicker?.Close(); // Arcane

        var types = _reflection.GetAllChildren<CircuitGate>();
        var gates = new Dictionary<string, List<CircuitGate>>();
        foreach (var type in types)
        {
            var gate = (CircuitGate) _sandbox.CreateInstance(type);
            var cat = gate.Category;
            if (cat == string.Empty)
                continue; // ignore hidden ones

            var list = gates.GetOrNew(cat);
            gate.AddVariants(list);
        }

        NewGatesContainer.AddChild(new Label()
        {
            Text = "Constants"
        });
        AddConstButton<BoolPickerWindow>("Bool");
        AddConstButton<NumberPickerWindow>("Number");
        AddConstButton<StringPickerWindow>("String");

        foreach (var (cat, list) in gates)
        {
            NewGatesContainer.AddChild(new Label()
            {
                Text = cat
            });

            foreach (var gate in list)
            {
                var evil = gate; // dogshit language...
                var button = new Button();
                button.Text = gate.Name;
                button.OnPressed += _ =>
                {
                    // make the new gate appear where you are scrolled for small windows, not the center of the "board"
                    evil.Pos = GatesScroll.GetScrollValue() - (Center * 0.5f + ScrollBias);
                    OnAddGate?.Invoke(evil);
                };
                CircuitGateControl.AddTooltip(button, gate);
                NewGatesContainer.AddChild(button);
            }
        }
    }

    private void AddConstButton<T>(string name) where T : GatePickerWindow, new()
    {
        var button = new Button();
        button.Text = name;
        button.OnPressed += _ =>
        {
            _constWindow?.Close();
            // Arcane-Start
            _swkPicker?.Close();
            if (SwkWebUiSupport.IsSwkEnabled())
            {
                OpenSwkPicker<T>(OpenLegacy);
                return;
            }

            OpenLegacy();
        };
        NewGatesContainer.AddChild(button);

        void OpenLegacy()
        {
            // Arcane-End
            // using new T() makes roslyn emit System.Activator stuff which sandbox forbids, do it with SandboxManager instead
            _constWindow = (T) _sandbox.CreateInstance(typeof(T));
            _constWindow.OpenCentered();
            _constWindow.OnPicked += gate => OnAddGate?.Invoke(gate);
            _constWindow.OnClose += () =>
            {
                _constWindow = null;
            };
        // Arcane-Edit-Start
        }
        // Arcane-Edit-End
    }

    // Arcane-Start
    private void OpenSwkPicker<T>(Action fallback) where T : GatePickerWindow
    {
        var window = new SwkFieldWindow();
        _swkPicker = window;
        window.OnClose += () => _swkPicker = null;
        window.OnFallbackToLegacy += () =>
        {
            if (_swkPicker != window || !IsOpen)
                return;

            window.Close();
            fallback();
        };
        window.OpenCentered();

        if (typeof(T) == typeof(BoolPickerWindow))
        {
            window.Configure("Circuit Constant: Boolean", "true", "Value", "Create", kind: SwkFieldKind.Boolean);
            window.OnValue += text =>
            {
                if (bool.TryParse(text, out var value))
                    Pick(value ? True.Instance : False.Instance);
            };
        }
        else if (typeof(T) == typeof(NumberPickerWindow))
        {
            window.Configure("Circuit Constant: Number", "0", "Value", "Create",
                placeholder: "Integer or decimal value", kind: SwkFieldKind.Number);
            window.OnValue += text =>
            {
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && float.IsFinite(value))
                    Pick(new Number(value));
            };
        }
        else
        {
            window.Configure("Circuit Constant: String", string.Empty, "Value", "Create", placeholder: "Hello, world!");
            window.OnValue += Pick;
        }

        void Pick(object value)
        {
            OnAddGate?.Invoke(new CircuitConstantGate(value));
            window.Close();
        }
    }
    // Arcane-End
}
