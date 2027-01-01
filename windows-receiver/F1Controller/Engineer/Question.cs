namespace F1Controller.Engineer;

/// <summary>One question from the phone's radio button. Repeats of a question share its id.</summary>
public readonly record struct Question(ushort Id, byte Topic, byte Target);
