using Ledge.Core.Services;
using Xunit;

public class ListEditingTests
{
    [Theory]
    [InlineData("- apples", 8, "Return", false, "- apples\n- ", 11)]
    [InlineData("* apples", 8, "Return", false, "* apples\n* ", 11)]
    [InlineData("• apples", 8, "Return", false, "• apples\n• ", 11)]
    [InlineData("9. apples", 9, "Return", false, "9. apples\n10. ", 14)]
    [InlineData("- ", 2, "Return", false, "", 0)]
    [InlineData("    - ", 6, "Back", false, "", 0)]
    [InlineData("- apples", 8, "Tab", false, "    - apples", 12)]
    [InlineData("    - apples", 12, "Tab", true, "- apples", 8)]
    [InlineData("- applepie", 7, "Return", false, "- apple\n- pie", 10)]
    [InlineData("hi\r\n- a", 7, "Return", false, "hi\r\n- a\r\n- ", 11)]
    public void EditsLists(string text, int caret, string key, bool shift, string expected, int expectedCaret)
    {
        var edit = ListEditing.Edit(text, caret, key, shift)!.Value;
        Assert.Equal(expected, text.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Text));
        Assert.Equal(expectedCaret, edit.Caret);
    }

    [Fact]
    public void LeavesOrdinaryTextAndShiftEnterAlone()
    {
        Assert.Null(ListEditing.Edit("ordinary text", 13, "Return"));
        Assert.Null(ListEditing.Edit("- item", 6, "Return", true));
        Assert.Null(ListEditing.Edit("- item", 6, "V"));
        Assert.Null(ListEditing.Edit("- item", 0, "Return"));
    }
}
