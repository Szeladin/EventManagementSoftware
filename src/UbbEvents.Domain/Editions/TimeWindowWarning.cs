namespace UbbEvents.Domain.Editions;

public enum TimeWindowWarning
{
    SubmissionEndsAfterEditionStart = 0,
    ApprovalEndsBeforeSubmission = 1,
    RegistrationStartsBeforeApprovalEnds = 2,
    RegistrationEndsAfterEdition = 3,
}