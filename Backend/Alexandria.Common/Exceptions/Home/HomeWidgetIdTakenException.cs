namespace Alexandria.Common.Exceptions.Home;

public sealed class HomeWidgetIdTakenException()
    : ConflictException("A widget with this ID already exists.", "Creates");