using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

public class AdminPermissionsTests
{
    [Fact]
    public void EveryCatalogPermissionHasALabelADescriptionACategoryAndBackendInfo()
    {
        Assert.NotEmpty(AdminPermissions.All);
        Assert.Equal(AdminPermissions.All, AdminPermissions.SuperAdminAll);

        foreach (var key in AdminPermissions.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(AdminPermissions.LabelAr(key)), "label: " + key);
            Assert.False(string.IsNullOrWhiteSpace(AdminPermissions.DescriptionAr(key)), "description: " + key);

            var category = AdminPermissions.CategoryOf(key);
            Assert.False(string.IsNullOrWhiteSpace(AdminPermissions.CategoryLabelAr(category)), "category: " + key);

            var backend = AdminPermissions.BackendInfo(key);
            Assert.False(string.IsNullOrWhiteSpace(backend.Service), "service: " + key);
            Assert.False(string.IsNullOrWhiteSpace(backend.Controller), "controller: " + key);
            Assert.False(string.IsNullOrWhiteSpace(backend.Actions), "actions: " + key);
        }
    }

    [Fact]
    public void PermissionTemplatesOnlyContainCatalogPermissions()
    {
        var templates = new[]
        {
            AdminPermissions.TemplateAdminFull,
            AdminPermissions.TemplateAdminFinancial,
            AdminPermissions.TemplateAdminMaintenance,
            AdminPermissions.TemplateAdminSuper,
            AdminPermissions.ResidentBasic
        };

        foreach (var template in templates)
        {
            Assert.NotEmpty(template);
            Assert.All(template, key => Assert.Contains(key, AdminPermissions.All));
        }
    }
}
