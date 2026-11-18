using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;

namespace AcgnuX.Source.Bussiness.Validation
{
    public class ValidateSyncPath : ValidationRule
    {
        public override ValidationResult Validate(object value, CultureInfo cultureInfo)
        {
            var bindingGroup = value as BindingGroup;
            //0=sourceObj (需要是DataContext)
            var sourceObj = bindingGroup.Items[0];

            object pcPath;
            object moblePath;

            _ = bindingGroup.TryGetValue(sourceObj, "PcPath", out pcPath);
            _ = bindingGroup.TryGetValue(sourceObj, "MobilePath", out moblePath);

            if (string.IsNullOrEmpty((string)pcPath))
            {
                return new ValidationResult(false, "需要填写电脑端目录");
            }

            if (string.IsNullOrEmpty((string)moblePath))
            {
                return new ValidationResult(false, "需要填写移动端目录");
            }
            try
            {
                DeviceSync.DevicePath.NormalizeFolder((string)moblePath);
                if (!System.IO.Path.IsPathFullyQualified((string)pcPath))
                    return new ValidationResult(false, "电脑端目录必须是完整路径。");
                System.IO.Path.GetFullPath((string)pcPath);
            }
            catch (Exception ex)
            {
                return new ValidationResult(false, ex.Message);
            }
            return ValidationResult.ValidResult;
        }
    }
}
