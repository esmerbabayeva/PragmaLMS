using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace Pragma.API.Configuration;

public static class LocalizedModelBindingMessages
{
    public const string ValidationCode = "Validation.Failed";
    public const string ValidationDetail = "Göndərilən məlumatlarda xəta var.";

    public static void Apply(MvcOptions options)
    {
        var messages = options.ModelBindingMessageProvider;
        messages.SetMissingBindRequiredValueAccessor(field => $"'{field}' sahəsi mütləqdir.");
        messages.SetMissingKeyOrValueAccessor(() => "Dəyər mütləqdir.");
        messages.SetMissingRequestBodyRequiredValueAccessor(() => "Sorğu gövdəsi boşdur.");
        messages.SetValueMustNotBeNullAccessor(value => $"'{value}' dəyəri boş ola bilməz.");
        messages.SetAttemptedValueIsInvalidAccessor((value, field) => $"'{value}' dəyəri '{field}' sahəsi üçün yanlışdır.");
        messages.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"'{value}' dəyəri yanlışdır.");
        messages.SetUnknownValueIsInvalidAccessor(field => $"'{field}' sahəsinin dəyəri yanlışdır.");
        messages.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Dəyər yanlışdır.");
        messages.SetValueIsInvalidAccessor(value => $"'{value}' dəyəri yanlışdır.");
        messages.SetValueMustBeANumberAccessor(field => $"'{field}' sahəsi rəqəm olmalıdır.");
        messages.SetNonPropertyValueMustBeANumberAccessor(() => "Dəyər rəqəm olmalıdır.");

        options.ModelMetadataDetailsProviders.Add(new RequiredMessageProvider());
    }

    private sealed class RequiredMessageProvider : IValidationMetadataProvider
    {
        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            foreach (var required in context.ValidationMetadata.ValidatorMetadata.OfType<RequiredAttribute>())
            {
                if (string.IsNullOrEmpty(required.ErrorMessage) && required.ErrorMessageResourceType is null)
                    required.ErrorMessage = "'{0}' sahəsi mütləqdir.";
            }
        }
    }
}
