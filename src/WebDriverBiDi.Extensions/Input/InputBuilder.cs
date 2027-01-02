// <copyright file="InputBuilder.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Input;

/// <summary>
/// Helper class to build a sequence of inputs suitable for use as payload to
/// the input.PerformActions command in the WebDriver BiDi protocol.
/// </summary>
public class InputBuilder
{
    private readonly Dictionary<string, SourceActions> sources = [];
    private KeyInputSource? defaultKeyInputSource;
    private PointerInputSource? defaultPointerInputSource;
    private WheelInputSource? defaultWheelInputSource;
    private NoneInputSource? defaultNoneInputSource;

    /// <summary>
    /// Gets the default key input source, which is created the first time it is used.
    /// </summary>
    public KeyInputSource DefaultKeyInputSource => this.defaultKeyInputSource ??= this.CreateKeyInputSource();

    /// <summary>
    /// Gets the default pointer input source, a mouse, which is created the first time it is used.
    /// Pointer sources created with <see cref="CreatePointerInputSource"/> never become the default.
    /// </summary>
    public PointerInputSource DefaultPointerInputSource => this.defaultPointerInputSource ??= this.CreatePointerInputSource(PointerType.Mouse);

    /// <summary>
    /// Gets the default wheel input source, which is created the first time it is used.
    /// </summary>
    public WheelInputSource DefaultWheelInputSource => this.defaultWheelInputSource ??= this.CreateWheelInputSource();

    /// <summary>
    /// Gets the default none input source, which is created the first time it is used.
    /// </summary>
    public NoneInputSource DefaultNoneInputSource => this.defaultNoneInputSource ??= this.CreateNoneInputSource();

    /// <summary>
    /// Creates a key input source.
    /// </summary>
    /// <returns>The input source.</returns>
    public KeyInputSource CreateKeyInputSource()
    {
        KeySourceActions source = new();
        this.AddSource(source);
        return new KeyInputSource(source.SourceId);
    }

    /// <summary>
    /// Creates a pointer input source.
    /// </summary>
    /// <param name="pointerType">The kind of pointer: a mouse, a pen, or a touch.</param>
    /// <returns>The input source.</returns>
    public PointerInputSource CreatePointerInputSource(PointerType pointerType)
    {
        PointerSourceActions source = new()
        {
            Parameters = new PointerParameters()
            {
                PointerType = pointerType,
            },
        };
        this.AddSource(source);
        return new PointerInputSource(source.SourceId, pointerType);
    }

    /// <summary>
    /// Creates a wheel input source.
    /// </summary>
    /// <returns>The input source.</returns>
    public WheelInputSource CreateWheelInputSource()
    {
        WheelSourceActions source = new();
        this.AddSource(source);
        return new WheelInputSource(source.SourceId);
    }

    /// <summary>
    /// Creates an input source that has no device. It performs pauses, for timing the other sources' actions, and scrolls
    /// elements into view.
    /// </summary>
    /// <returns>The input source.</returns>
    public NoneInputSource CreateNoneInputSource()
    {
        NoneSourceActions source = new();
        this.AddSource(source);
        return new NoneInputSource(source.SourceId);
    }

    /// <summary>
    /// Removes every input source and action, including the default input sources.
    /// </summary>
    public void Clear()
    {
        this.sources.Clear();
        this.defaultKeyInputSource = null;
        this.defaultPointerInputSource = null;
        this.defaultWheelInputSource = null;
        this.defaultNoneInputSource = null;
    }

    /// <summary>
    /// Adds an action as a tick of its own, in which every other input source pauses.
    /// </summary>
    /// <param name="actionToAdd">The action.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when the action's input source was not created by this builder.</exception>
    /// <exception cref="WebDriverBiDiException">Thrown when the action's kind is not one its input source performs.</exception>
    public InputBuilder AddAction(InputAction actionToAdd)
    {
        return this.AddActions(actionToAdd);
    }

    /// <summary>
    /// Adds actions performed together, as one tick, in which every input source without an action pauses.
    /// </summary>
    /// <param name="actionsToAdd">The actions, at most one for each input source.</param>
    /// <returns>This builder, for chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when an action's input source was not created by this builder, or two actions share one.</exception>
    /// <exception cref="WebDriverBiDiException">Thrown when an action's kind is not one its input source performs.</exception>
    /// <remarks>When this method throws, it has added none of the actions.</remarks>
    public InputBuilder AddActions(params InputAction[] actionsToAdd)
    {
        HashSet<string> usedSources = [];
        List<Action> appends = [];
        foreach (InputAction inputAction in actionsToAdd)
        {
            if (!this.sources.TryGetValue(inputAction.SourceId, out SourceActions? source))
            {
                throw new ArgumentException($"Builder does not contain an input source for ID {inputAction.SourceId}", nameof(actionsToAdd));
            }

            if (!usedSources.Add(inputAction.SourceId))
            {
                throw new ArgumentException("You can only add one action per input source for a single tick.", nameof(actionsToAdd));
            }

            appends.Add(PrepareAppend(source, inputAction));
        }

        foreach (Action append in appends)
        {
            append();
        }

        foreach (SourceActions source in this.sources.Values)
        {
            if (!usedSources.Contains(source.SourceId))
            {
                PrepareAppend(source, null)();
            }
        }

        return this;
    }

    /// <summary>
    /// Builds the action sequences of every input source, for <see cref="PerformActionsCommandParameters.Actions"/>.
    /// </summary>
    /// <returns>The action sequences.</returns>
    public List<SourceActions> Build()
    {
        return [.. this.sources.Values];
    }

    // Returns what appends the action, or a pause when there is none. An action of the wrong kind throws here, before
    // anything is appended.
    private static Action PrepareAppend(SourceActions source, InputAction? inputAction)
    {
        switch (source)
        {
            case KeySourceActions keySource:
                IKeySourceAction keyAction = inputAction?.AsActionType<IKeySourceAction>() ?? new PauseAction();
                return () => keySource.Actions.Add(keyAction);
            case PointerSourceActions pointerSource:
                IPointerSourceAction pointerAction = inputAction?.AsActionType<IPointerSourceAction>() ?? new PauseAction();
                return () => pointerSource.Actions.Add(pointerAction);
            case WheelSourceActions wheelSource:
                IWheelSourceAction wheelAction = inputAction?.AsActionType<IWheelSourceAction>() ?? new PauseAction();
                return () => wheelSource.Actions.Add(wheelAction);
            default:
                INoneSourceAction noneAction = inputAction?.AsActionType<INoneSourceAction>() ?? new PauseAction();
                return () => ((NoneSourceActions)source).Actions.Add(noneAction);
        }
    }

    private static int CountActions(SourceActions source)
    {
        return source switch
        {
            KeySourceActions keySource => keySource.Actions.Count,
            PointerSourceActions pointerSource => pointerSource.Actions.Count,
            WheelSourceActions wheelSource => wheelSource.Actions.Count,
            _ => ((NoneSourceActions)source).Actions.Count,
        };
    }

    // A new source pauses through every tick already added, so that its first action lines up with the next tick.
    private void AddSource(SourceActions source)
    {
        int tickCount = 0;
        foreach (SourceActions existingSource in this.sources.Values)
        {
            tickCount = Math.Max(tickCount, CountActions(existingSource));
        }

        for (int tick = 0; tick < tickCount; tick++)
        {
            PrepareAppend(source, null)();
        }

        this.sources[source.SourceId] = source;
    }
}
