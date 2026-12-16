// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.LinuxFramebuffer.Input;

namespace Greetings.App.Input;

internal sealed class CompositeInputBackend(IInputBackend first, IInputBackend second) : IInputBackend
{
    public void Initialize(IScreenInfoProvider screen, Action<Avalonia.Input.Raw.RawInputEventArgs> onInput)
    {
        first.Initialize(screen, onInput);
        second.Initialize(screen, onInput);
    }

    public void SetInputRoot(Avalonia.Input.IInputRoot root)
    {
        first.SetInputRoot(root);
        second.SetInputRoot(root);
    }
}
