using FluentValidation;
using NutritionApi.Dtos;

namespace NutritionApi.Validators;

public class OidcLoginValidator : AbstractValidator<OidcLoginRequest>
{
    public OidcLoginValidator() { RuleFor(x => x.IdToken).NotEmpty().MaximumLength(8192); }
}
public class EmailOtpRequestValidator : AbstractValidator<EmailOtpRequest>
{
    public EmailOtpRequestValidator() { RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(320); }
}
public class EmailOtpVerifyValidator : AbstractValidator<EmailOtpVerifyRequest>
{
    public EmailOtpVerifyValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Code).NotEmpty().Length(4, 10);
    }
}
public class PhoneOtpRequestValidator : AbstractValidator<PhoneOtpRequest>
{
    public PhoneOtpRequestValidator() { RuleFor(x => x.Phone).NotEmpty().Matches(@"^\+?[0-9]{6,20}$"); }
}
public class PhoneOtpVerifyValidator : AbstractValidator<PhoneOtpVerifyRequest>
{
    public PhoneOtpVerifyValidator()
    {
        RuleFor(x => x.Phone).NotEmpty().Matches(@"^\+?[0-9]{6,20}$");
        RuleFor(x => x.Code).NotEmpty().Length(4, 10);
    }
}
public class RefreshValidator : AbstractValidator<RefreshRequest>
{
    public RefreshValidator() { RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512); }
}
public class UpdateUserValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserValidator() { RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100); }
}
public class UpdateProfileValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.HeightCm).InclusiveBetween(50, 300).When(x => x.HeightCm.HasValue);
        RuleFor(x => x.Timezone).MaximumLength(64).When(x => x.Timezone != null);
        RuleFor(x => x.Sex).IsInEnum().When(x => x.Sex != null);
        RuleFor(x => x.ActivityLevel).IsInEnum().When(x => x.ActivityLevel != null);
    }
}
public class SetGoalValidator : AbstractValidator<SetGoalRequest>
{
    public SetGoalValidator()
    {
        RuleFor(x => x.TargetKcal).InclusiveBetween(500, 10000);
        RuleFor(x => x.ProteinG).InclusiveBetween(0, 1000);
        RuleFor(x => x.CarbsG).InclusiveBetween(0, 2000);
        RuleFor(x => x.FatG).InclusiveBetween(0, 1000);
    }
}
public class NutrientsValidator : AbstractValidator<NutrientsDto>
{
    public NutrientsValidator()
    {
        RuleFor(x => x.Per).GreaterThan(0);
        RuleForEach(x => new[] { x.Kcal, x.ProteinG, x.CarbsG, x.FatG, x.FiberG, x.SugarG, x.SaturatedFatG, x.SaltG })
            .GreaterThanOrEqualTo(0).LessThanOrEqualTo(100000);
    }
}
public class CreateProductValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Barcode).Matches(@"^[0-6,8-9]{6,14}$").When(x => !string.IsNullOrEmpty(x.Barcode));
        RuleFor(x => x.Nutrients).NotNull().SetValidator(new NutrientsValidator());
    }
}
public class UpdateProductValidator : AbstractValidator<UpdateProductRequest>
{
    public UpdateProductValidator()
    {
        RuleFor(x => x.Name).MaximumLength(300).When(x => x.Name != null);
        RuleFor(x => x.Nutrients!).SetValidator(new NutrientsValidator()).When(x => x.Nutrients != null);
    }
}
public class PresignValidator : AbstractValidator<PresignRequest>
{
    public PresignValidator()
    {
        RuleFor(x => x.ContentType).NotEmpty().MaximumLength(100);
        RuleFor(x => x.SizeBytes).InclusiveBetween(1, 10_000_000);
    }
}
public class ScanBarcodeValidator : AbstractValidator<ScanBarcodeRequest>
{
    public ScanBarcodeValidator() { RuleFor(x => x.Code).NotEmpty().MaximumLength(32); }
}
public class DiaryItemInputValidator : AbstractValidator<DiaryItemInput>
{
    public DiaryItemInputValidator()
    {
        RuleFor(x => x.Grams).InclusiveBetween(0.1, 100000);
        RuleFor(x => x).Must(x => x.ProductId.HasValue || x.RecipeId.HasValue || !string.IsNullOrWhiteSpace(x.CustomName))
            .WithMessage("Item needs ProductId, RecipeId or CustomName");
    }
}
public class CreateDiaryEntryValidator : AbstractValidator<CreateDiaryEntryRequest>
{
    public CreateDiaryEntryValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.MealType).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(2000).When(x => x.Note != null);
        RuleForEach(x => x.Items).SetValidator(new DiaryItemInputValidator());
        RuleFor(x => x.Items).NotEmpty();
    }
}
public class UpdateDiaryEntryValidator : AbstractValidator<UpdateDiaryEntryRequest>
{
    public UpdateDiaryEntryValidator()
    {
        RuleFor(x => x.MealType).IsInEnum().When(x => x.MealType != null);
        RuleForEach(x => x.Items!).SetValidator(new DiaryItemInputValidator()).When(x => x.Items != null);
    }
}
public class ParseValidator : AbstractValidator<ParseRequest>
{
    public ParseValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Text) || !string.IsNullOrWhiteSpace(x.AudioUrl))
            .WithMessage("Provide Text or AudioUrl");
        RuleFor(x => x.Text).MaximumLength(4000).When(x => x.Text != null);
    }
}
public class QuickAddValidator : AbstractValidator<QuickAddRequest>
{
    public QuickAddValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Text) || !string.IsNullOrWhiteSpace(x.AudioUrl));
        RuleFor(x => x.ClientId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.MealType).IsInEnum();
    }
}
public class ConfirmParseValidator : AbstractValidator<ConfirmParseRequest>
{
    public ConfirmParseValidator()
    {
        RuleFor(x => x.JobId).NotEmpty();
        RuleFor(x => x.ClientId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.MealType).IsInEnum();
        RuleForEach(x => x.Items).SetValidator(new ConfirmItemValidator());
        RuleFor(x => x.Items).NotEmpty();
    }
}
public class ConfirmItemValidator : AbstractValidator<ConfirmItem>
{
    public ConfirmItemValidator()
    {
        RuleFor(x => x.Grams).InclusiveBetween(0.1, 100000);
        RuleFor(x => x.CustomName).NotEmpty().When(x => x.ProductId == null).MaximumLength(300);
    }
}
public class CreateRecipeValidator : AbstractValidator<CreateRecipeRequest>
{
    public CreateRecipeValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Servings).InclusiveBetween(0.1, 1000);
        RuleFor(x => x.Instructions).MaximumLength(20000).When(x => x.Instructions != null);
    }
}
public class AddRecipeItemValidator : AbstractValidator<AddRecipeItemRequest>
{
    public AddRecipeItemValidator()
    {
        RuleFor(x => x.Grams).InclusiveBetween(0.1, 100000);
        RuleFor(x => x).Must(x => x.ProductId.HasValue || !string.IsNullOrWhiteSpace(x.CustomName));
    }
}
public class LogRecipeValidator : AbstractValidator<LogRecipeRequest>
{
    public LogRecipeValidator()
    {
        RuleFor(x => x.Servings).InclusiveBetween(0.01, 1000);
        RuleFor(x => x.ClientId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.MealType).IsInEnum();
    }
}
public class CreateMealPlanValidator : AbstractValidator<CreateMealPlanRequest>
{
    public CreateMealPlanValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.EndDate).GreaterThanOrEqualTo(x => x.StartDate);
    }
}
public class MealPlanItemInputValidator : AbstractValidator<MealPlanItemInput>
{
    public MealPlanItemInputValidator()
    {
        RuleFor(x => x.MealType).IsInEnum();
        RuleFor(x => x).Must(x => x.RecipeId.HasValue || x.ProductId.HasValue);
        RuleFor(x => x.Grams).InclusiveBetween(0.1, 100000).When(x => x.Grams.HasValue);
        RuleFor(x => x.Servings).InclusiveBetween(0.01, 1000).When(x => x.Servings.HasValue);
    }
}
public class CreateGroceryListValidator : AbstractValidator<CreateGroceryListRequest>
{
    public CreateGroceryListValidator() { RuleFor(x => x.Name).NotEmpty().MaximumLength(200); }
}
public class AddGroceryItemValidator : AbstractValidator<AddGroceryItemRequest>
{
    public AddGroceryItemValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Grams).InclusiveBetween(0.1, 1000000).When(x => x.Grams.HasValue);
    }
}
public class PatchGroceryItemValidator : AbstractValidator<PatchGroceryItemRequest>
{
    public PatchGroceryItemValidator()
    {
        RuleFor(x => x.Name).MaximumLength(300).When(x => x.Name != null);
        RuleFor(x => x.Grams).InclusiveBetween(0.1, 1000000).When(x => x.Grams.HasValue);
    }
}
public class WeightInputValidator : AbstractValidator<WeightInput>
{
    public WeightInputValidator()
    {
        RuleFor(x => x.Kg).InclusiveBetween(2, 700);
        RuleFor(x => x.Source).IsInEnum();
        RuleFor(x => x.ClientId).MaximumLength(64).When(x => x.ClientId != null);
    }
}
public class ActivityInputValidator : AbstractValidator<ActivityInput>
{
    public ActivityInputValidator()
    {
        RuleFor(x => x.DurationS).InclusiveBetween(1, 24 * 3600 * 7);
        RuleFor(x => x.Type).NotEmpty().MaximumLength(100);
        RuleFor(x => x.KcalBurned).InclusiveBetween(0, 100000);
        RuleFor(x => x.Source).IsInEnum();
        RuleFor(x => x.ExternalId).MaximumLength(128).When(x => x.ExternalId != null);
    }
}
public class PushPayloadValidator : AbstractValidator<PushPayload>
{
    public PushPayloadValidator()
    {
        RuleForEach(x => x.Weights).ChildRules(w =>
        {
            w.RuleFor(x => x.Kg).InclusiveBetween(2, 700);
            w.RuleFor(x => x.ClientId).MaximumLength(64).When(x => x.ClientId != null);
        });
        RuleForEach(x => x.Nutrition).ChildRules(n =>
        {
            n.RuleFor(x => x.MealType).IsInEnum();
            n.RuleForEach(x => x.Foods).ChildRules(f =>
            {
                f.RuleFor(x => x.Grams).InclusiveBetween(0.1, 100000);
                f.RuleFor(x => x.Name).MaximumLength(300).When(x => x.Name != null);
            });
        });
        RuleForEach(x => x.Activities).ChildRules(a =>
        {
            a.RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(128);
            a.RuleFor(x => x.DurationS).InclusiveBetween(1, 24 * 3600 * 7);
            a.RuleFor(x => x.KcalBurned).InclusiveBetween(0, 100000);
        });
    }
}
