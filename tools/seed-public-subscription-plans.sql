/*
    Public launch subscription catalog seed.
    Run against the intended application database after reviewing the commercial terms.
    This script is idempotent and never edits an existing plan or subscription.
    Monthly prices (EGP): Starter 99, Growth 249, Pro 499, Enterprise custom.
    Annual price is 10 monthly payments; quarterly and semi-annual are undiscounted.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @Plans TABLE
(
    Code nvarchar(40) NOT NULL,
    Name nvarchar(100) NOT NULL,
    Monthly decimal(18,2) NOT NULL,
    Annual decimal(18,2) NOT NULL,
    Quarterly decimal(18,2) NOT NULL,
    SemiAnnual decimal(18,2) NOT NULL,
    MaxBuildings int NULL,
    MaxUsers int NULL,
    SortOrder int NOT NULL
);

INSERT @Plans VALUES
('PUBLIC-STARTER','Starter',99,990,297,594,1,10,10),
('PUBLIC-GROWTH','Growth',249,2490,747,1494,5,60,20),
('PUBLIC-PRO','Professional',499,4990,1497,2994,20,250,30),
('PUBLIC-ENTERPRISE','Enterprise',0,0,0,0,NULL,NULL,40);

IF EXISTS
(
    SELECT 1
    FROM @Plans x
    JOIN dbo.SubscriptionPlans p ON p.Code=x.Code
    WHERE p.CurrencyCode<>'EGP'
       OR p.MonthlyPrice<>x.Monthly
       OR p.AnnualPrice<>x.Annual
       OR p.QuarterlyPrice<>x.Quarterly
       OR p.SemiAnnualPrice<>x.SemiAnnual
       OR ISNULL(p.MaxBuildings,-1)<>ISNULL(x.MaxBuildings,-1)
       OR ISNULL(p.MaxUsers,-1)<>ISNULL(x.MaxUsers,-1)
)
    THROW 51000, 'An existing public plan has different commercial terms. No changes were made.', 1;

INSERT dbo.SubscriptionPlans
(
    PlanId,Code,Name,CurrencyCode,MonthlyPrice,AnnualPrice,QuarterlyPrice,
    SemiAnnualPrice,MaxBuildings,MaxUsers,IsActive,SortOrder,CreatedAtUtc
)
SELECT
    NEWID(),x.Code,x.Name,'EGP',x.Monthly,x.Annual,x.Quarterly,
    x.SemiAnnual,x.MaxBuildings,x.MaxUsers,1,x.SortOrder,SYSUTCDATETIME()
FROM @Plans x
WHERE NOT EXISTS (SELECT 1 FROM dbo.SubscriptionPlans p WHERE p.Code=x.Code);

DECLARE @FeatureKeys TABLE (FeatureKey nvarchar(100) NOT NULL);
INSERT @FeatureKeys VALUES
('building_management'),('resident_management'),('building_settings'),
('maintenance'),('polls'),('wallet'),('expenses'),('revenues'),
('financial_categories'),('invoices'),('whatsapp'),('notifications'),
('qr_access'),('dvr_cctv'),('presence'),('reports'),('audit_logs');

INSERT dbo.PlanFeatures (PlanFeatureId,PlanId,FeatureKey,IsEnabled,LimitValue)
SELECT NEWID(),p.PlanId,f.FeatureKey,1,NULL
FROM dbo.SubscriptionPlans p
CROSS JOIN @FeatureKeys f
WHERE p.Code IN ('PUBLIC-STARTER','PUBLIC-GROWTH','PUBLIC-PRO','PUBLIC-ENTERPRISE')
  AND NOT EXISTS
  (
      SELECT 1 FROM dbo.PlanFeatures pf
      WHERE pf.PlanId=p.PlanId AND pf.FeatureKey=f.FeatureKey
  );

COMMIT TRANSACTION;

SELECT p.Code,p.Name,p.CurrencyCode,p.MonthlyPrice,p.AnnualPrice,
       p.QuarterlyPrice,p.SemiAnnualPrice,p.MaxBuildings,p.MaxUsers,p.IsActive,
       (SELECT COUNT(*) FROM dbo.PlanFeatures f
        WHERE f.PlanId=p.PlanId AND f.IsEnabled=1) AS EnabledFeatures
FROM dbo.SubscriptionPlans p
WHERE p.Code IN ('PUBLIC-STARTER','PUBLIC-GROWTH','PUBLIC-PRO','PUBLIC-ENTERPRISE')
ORDER BY p.SortOrder;
