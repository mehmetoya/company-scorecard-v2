using Scorecard.Domain.Expenses;

namespace Scorecard.Domain.Tests.Expenses;

/// <summary>Spec 0008 R-3: a category's name and its uniqueness key.</summary>
public sealed class ExpenseCategoryTests
{
    [Fact]
    public void Key_IgnoresCaseAndOuterSpace_ByTurkishRules()
    {
        Assert.Equal(ExpenseCategory.KeyOf(" kira "), ExpenseCategory.KeyOf("KİRA"));
        Assert.Equal(ExpenseCategory.KeyOf("ISINMA"), ExpenseCategory.KeyOf("ısınma"));
        Assert.NotEqual(ExpenseCategory.KeyOf("KIRA"), ExpenseCategory.KeyOf("kira"));

        var (category, error) = ExpenseCategory.Create(Guid.NewGuid(), Guid.NewGuid(), "  Yakıt ");
        Assert.Null(error);
        Assert.Equal(("Yakıt", "yakıt", null), (category!.Name, category.NameKey, category.DefaultOrder));
    }

    [Fact]
    public void Create_RejectsBlankAndLongNames()
    {
        Assert.Equal("name", ExpenseCategory.Create(Guid.NewGuid(), Guid.NewGuid(), "  ").Error?.Field);
        Assert.Equal("name", ExpenseCategory.Create(Guid.NewGuid(), Guid.NewGuid(), null).Error?.Field);
        Assert.Equal("name", ExpenseCategory.Create(Guid.NewGuid(), Guid.NewGuid(), new string('a', 61)).Error?.Field);
        Assert.Null(ExpenseCategory.Create(Guid.NewGuid(), Guid.NewGuid(), new string('a', 60)).Error);
    }
}
