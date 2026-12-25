namespace Stifinder.Safety.Tests.Subjects;

public sealed class SubjectTests
{
    [Fact]
    public void This_run_tests_the_program_itself() =>
        Assert.SkipWhen(Subject.IsToy, "STIFINDER_SUBJECT=toy: this run says something about the tests, not about the program.");
}
