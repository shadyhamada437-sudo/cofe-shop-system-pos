-- ============================================================================
-- CS312 - Modern Development Tools
-- Coffee Shop POS System (Brew Haven) - SQL Server Database Schema & Seed Data
-- ============================================================================
-- Target: SQL Server / SQL Server Express / LocalDB ((localdb)\MSSQLLocalDB)
-- ============================================================================

IF DB_ID(N'CoffeeShopPOS') IS NULL
BEGIN
    CREATE DATABASE [CoffeeShopPOS];
END
GO

USE [CoffeeShopPOS];
GO

SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. TABLES (Relational Schema with Primary Keys, Foreign Keys & Constraints)
-- ============================================================================

-- Categories Table
IF OBJECT_ID(N'dbo.Categories', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Categories
    (
        Id          INT IDENTITY(1,1) NOT NULL,
        Name        NVARCHAR(100)     NOT NULL,
        Description NVARCHAR(300)     NULL,
        CONSTRAINT PK_Categories PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_Categories_Name UNIQUE (Name)
    );
END
GO

-- Products Table
IF OBJECT_ID(N'dbo.Products', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Products
    (
        Id            INT IDENTITY(1,1) NOT NULL,
        Name          NVARCHAR(120)     NOT NULL,
        CategoryId    INT               NOT NULL,
        Description   NVARCHAR(400)     NULL,
        SellingPrice  DECIMAL(10, 2)    NOT NULL,
        CostPrice     DECIMAL(10, 2)    NOT NULL,
        StockQuantity INT               NOT NULL CONSTRAINT DF_Products_Stock DEFAULT (0),
        ImagePath     NVARCHAR(260)     NULL,
        IsAvailable   BIT               NOT NULL CONSTRAINT DF_Products_Available DEFAULT (1),
        CONSTRAINT PK_Products PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_Products_Categories FOREIGN KEY (CategoryId) REFERENCES dbo.Categories (Id),
        CONSTRAINT CK_Products_SellingPrice CHECK (SellingPrice > 0),
        CONSTRAINT CK_Products_CostPrice CHECK (CostPrice > 0),
        CONSTRAINT CK_Products_Stock CHECK (StockQuantity >= 0)
    );
END
GO

-- Cashiers Table
IF OBJECT_ID(N'dbo.Cashiers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Cashiers
    (
        Id       INT IDENTITY(1,1) NOT NULL,
        Name     NVARCHAR(100)     NOT NULL,
        Username NVARCHAR(60)      NOT NULL,
        Password NVARCHAR(100)     NOT NULL,
        Role     NVARCHAR(30)      NOT NULL,
        CONSTRAINT PK_Cashiers PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_Cashiers_Username UNIQUE (Username),
        CONSTRAINT CK_Cashiers_Role CHECK (Role IN (N'Admin', N'Cashier'))
    );
END
GO

-- AppSettings Table (Single Configuration Row)
IF OBJECT_ID(N'dbo.AppSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AppSettings
    (
        Id              INT            NOT NULL CONSTRAINT DF_AppSettings_Id DEFAULT (1),
        ShopName        NVARCHAR(120)  NOT NULL,
        Address         NVARCHAR(250)  NOT NULL,
        Phone           NVARCHAR(40)   NOT NULL,
        Currency        NVARCHAR(10)   NOT NULL,
        TaxRate         DECIMAL(5, 2)  NOT NULL,
        DefaultDiscount DECIMAL(5, 2)  NOT NULL,
        ReceiptFooter   NVARCHAR(300)  NOT NULL,
        LogoPath        NVARCHAR(260)  NULL,
        CONSTRAINT PK_AppSettings PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT CK_AppSettings_SingleRow CHECK (Id = 1),
        CONSTRAINT CK_AppSettings_TaxRate CHECK (TaxRate >= 0 AND TaxRate <= 100),
        CONSTRAINT CK_AppSettings_Discount CHECK (DefaultDiscount >= 0 AND DefaultDiscount <= 100)
    );
END
GO

-- Sales Table
IF OBJECT_ID(N'dbo.Sales', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sales
    (
        Id             INT IDENTITY(1,1) NOT NULL,
        TransactionId  NVARCHAR(30)      NOT NULL,
        SaleDateTime   DATETIME2(0)      NOT NULL,
        CashierId      INT               NOT NULL,
        OrderType      NVARCHAR(20)      NOT NULL,
        Subtotal       DECIMAL(10, 2)    NOT NULL,
        Discount       DECIMAL(10, 2)    NOT NULL,
        TaxRate        DECIMAL(5, 2)     NOT NULL,
        Tax            DECIMAL(10, 2)    NOT NULL,
        Total          DECIMAL(10, 2)    NOT NULL,
        PaymentMethod  NVARCHAR(20)      NOT NULL,
        AmountReceived DECIMAL(10, 2)    NOT NULL,
        ChangeDue      DECIMAL(10, 2)    NOT NULL,
        Status         NVARCHAR(20)      NOT NULL CONSTRAINT DF_Sales_Status DEFAULT (N'Completed'),
        CONSTRAINT PK_Sales PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT UQ_Sales_TransactionId UNIQUE (TransactionId),
        CONSTRAINT FK_Sales_Cashiers FOREIGN KEY (CashierId) REFERENCES dbo.Cashiers (Id),
        CONSTRAINT CK_Sales_OrderType CHECK (OrderType IN (N'DineIn', N'Takeaway')),
        CONSTRAINT CK_Sales_PaymentMethod CHECK (PaymentMethod IN (N'Cash', N'Card', N'Other')),
        CONSTRAINT CK_Sales_Status CHECK (Status IN (N'Completed', N'Cancelled', N'Refunded'))
    );
END
GO

-- SaleItems Table
IF OBJECT_ID(N'dbo.SaleItems', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SaleItems
    (
        Id          INT IDENTITY(1,1) NOT NULL,
        SaleId      INT               NOT NULL,
        ProductId   INT               NOT NULL,
        ProductName NVARCHAR(120)     NOT NULL,
        UnitPrice   DECIMAL(10, 2)    NOT NULL,
        Quantity    INT               NOT NULL,
        LineTotal   AS (CONVERT(DECIMAL(12, 2), UnitPrice * Quantity)) PERSISTED,
        CONSTRAINT PK_SaleItems PRIMARY KEY CLUSTERED (Id),
        CONSTRAINT FK_SaleItems_Sales FOREIGN KEY (SaleId) REFERENCES dbo.Sales (Id) ON DELETE CASCADE,
        CONSTRAINT FK_SaleItems_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products (Id),
        CONSTRAINT CK_SaleItems_Quantity CHECK (Quantity > 0)
    );
END
GO

-- ============================================================================
-- 2. INITIAL / SAMPLE SEED DATA (Idempotent - inserts only when empty)
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM dbo.Categories)
BEGIN
    SET IDENTITY_INSERT dbo.Categories ON;
    INSERT INTO dbo.Categories (Id, Name, Description) VALUES
        (1, N'Espresso',    N'Concentrated coffee shots and espresso-based drinks'),
        (2, N'Hot Coffee',  N'Classic brewed hot coffee beverages'),
        (3, N'Iced Coffee', N'Chilled and iced coffee drinks'),
        (4, N'Tea',         N'Hot and iced tea selections'),
        (5, N'Frappes',     N'Blended frozen coffee and cream beverages'),
        (6, N'Desserts',    N'Sweet treats and pastry desserts'),
        (7, N'Bakery',      N'Freshly baked bread, muffins, and pastries');
    SET IDENTITY_INSERT dbo.Categories OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Products)
BEGIN
    SET IDENTITY_INSERT dbo.Products ON;
    INSERT INTO dbo.Products (Id, Name, CategoryId, Description, SellingPrice, CostPrice, StockQuantity, ImagePath, IsAvailable) VALUES
        (1,  N'Classic Espresso',       1, N'Rich, full-bodied single shot of espresso',       2.50, 0.80, 200, N'', 1),
        (2,  N'Double Shot Espresso',   1, N'Intense double shot for the bold coffee lover',   3.50, 1.20, 180, N'', 1),
        (3,  N'Caramel Latte',          2, N'Smooth latte with rich caramel drizzle',          4.75, 1.50, 150, N'', 1),
        (4,  N'Cappuccino',             2, N'Equal parts espresso, steamed milk, and foam',    4.25, 1.30, 160, N'', 1),
        (5,  N'Iced Americano',         3, N'Chilled espresso over ice with cold water',       3.75, 1.00, 170, N'', 1),
        (6,  N'Iced Vanilla Latte',     3, N'Creamy iced latte infused with vanilla syrup',    5.00, 1.60, 140, N'', 1),
        (7,  N'English Breakfast Tea',  4, N'Full-bodied black tea blend',                     3.00, 0.60, 200, N'', 1),
        (8,  N'Matcha Green Tea Latte', 4, N'Premium matcha whisked with steamed milk',        4.50, 1.80, 120, N'', 1),
        (9,  N'Mocha Frappe',           5, N'Blended chocolate and coffee with whipped cream', 5.50, 1.90, 130, N'', 1),
        (10, N'Caramel Frappe',         5, N'Frozen caramel coffee blend topped with cream',   5.50, 1.85, 130, N'', 1),
        (11, N'Tiramisu Slice',         6, N'Classic Italian coffee-flavored layered dessert', 6.00, 2.50, 40,  N'', 1),
        (12, N'Chocolate Brownie',      6, N'Warm fudgy brownie with cocoa chunks',            4.00, 1.40, 60,  N'', 1),
        (13, N'Butter Croissant',       7, N'Flaky, golden French-style butter croissant',     3.25, 1.00, 80,  N'', 1),
        (14, N'Blueberry Muffin',       7, N'Soft muffin loaded with fresh blueberries',       3.50, 1.10, 70,  N'', 1),
        (15, N'Cinnamon Roll',          7, N'Warm cinnamon roll with cream cheese icing',      3.75, 1.20, 65,  N'', 1);
    SET IDENTITY_INSERT dbo.Products OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Cashiers)
BEGIN
    SET IDENTITY_INSERT dbo.Cashiers ON;
    INSERT INTO dbo.Cashiers (Id, Name, Username, Password, Role) VALUES
        (1, N'Admin User',   N'admin',   N'admin123', N'Admin'),
        (2, N'Jane Cashier', N'cashier', N'pass123',  N'Cashier');
    SET IDENTITY_INSERT dbo.Cashiers OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.AppSettings)
BEGIN
    INSERT INTO dbo.AppSettings (Id, ShopName, Address, Phone, Currency, TaxRate, DefaultDiscount, ReceiptFooter, LogoPath)
    VALUES (1, N'Brew Haven', N'123 Coffee Street, Cityville', N'(555) 123-4567', N'$', 14.00, 0.00, N'Thank you for visiting Brew Haven!', N'');
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Sales)
BEGIN
    DECLARE @Today DATETIME2(0) = CAST(CAST(GETDATE() AS DATE) AS DATETIME2(0));

    SET IDENTITY_INSERT dbo.Sales ON;
    INSERT INTO dbo.Sales (Id, TransactionId, SaleDateTime, CashierId, OrderType, Subtotal, Discount, TaxRate, Tax, Total, PaymentMethod, AmountReceived, ChangeDue, Status) VALUES
        (1,  N'TXN-001', DATEADD(MINUTE, 495,  DATEADD(DAY, -26, @Today)), 1, N'DineIn',   12.75, 0.00, 14.00, 1.79, 14.54, N'Cash',  20.00, 5.46, N'Completed'),
        (2,  N'TXN-002', DATEADD(MINUTE, 570,  DATEADD(DAY, -24, @Today)), 2, N'Takeaway',  9.50, 0.00, 14.00, 1.33, 10.83, N'Card',  10.83, 0.00, N'Completed'),
        (3,  N'TXN-003', DATEADD(MINUTE, 600,  DATEADD(DAY, -21, @Today)), 1, N'DineIn',   13.25, 1.00, 14.00, 1.72, 13.97, N'Cash',  20.00, 6.03, N'Completed'),
        (4,  N'TXN-004', DATEADD(MINUTE, 705,  DATEADD(DAY, -19, @Today)), 2, N'Takeaway', 11.50, 0.00, 14.00, 1.61, 13.11, N'Card',  13.11, 0.00, N'Completed'),
        (5,  N'TXN-005', DATEADD(MINUTE, 860,  DATEADD(DAY, -16, @Today)), 1, N'DineIn',   18.50, 0.00, 14.00, 2.59, 21.09, N'Cash',  25.00, 3.91, N'Completed'),
        (6,  N'TXN-006', DATEADD(MINUTE, 530,  DATEADD(DAY, -14, @Today)), 2, N'Takeaway',  5.00, 0.00, 14.00, 0.70,  5.70, N'Cash',  10.00, 4.30, N'Completed'),
        (7,  N'TXN-007', DATEADD(MINUTE, 790,  DATEADD(DAY, -12, @Today)), 1, N'DineIn',   13.75, 0.50, 14.00, 1.86, 15.11, N'Card',  15.11, 0.00, N'Completed'),
        (8,  N'TXN-008', DATEADD(MINUTE, 930,  DATEADD(DAY, -10, @Today)), 2, N'Takeaway', 13.00, 0.00, 14.00, 1.82, 14.82, N'Cash',  20.00, 5.18, N'Completed'),
        (9,  N'TXN-009', DATEADD(MINUTE, 545,  DATEADD(DAY, -8,  @Today)), 1, N'DineIn',   11.00, 0.00, 14.00, 1.54, 12.54, N'Other', 12.54, 0.00, N'Completed'),
        (10, N'TXN-010', DATEADD(MINUTE, 960,  DATEADD(DAY, -6,  @Today)), 2, N'DineIn',   18.50, 2.00, 14.00, 2.31, 18.81, N'Card',  18.81, 0.00, N'Completed'),
        (11, N'TXN-011', DATEADD(MINUTE, 640,  DATEADD(DAY, -5,  @Today)), 1, N'Takeaway',  9.25, 0.00, 14.00, 1.30, 10.55, N'Cash',  15.00, 4.45, N'Completed'),
        (12, N'TXN-012', DATEADD(MINUTE, 735,  DATEADD(DAY, -4,  @Today)), 2, N'DineIn',   13.75, 0.00, 14.00, 1.93, 15.68, N'Card',  15.68, 0.00, N'Completed'),
        (13, N'TXN-013', DATEADD(MINUTE, 895,  DATEADD(DAY, -3,  @Today)), 1, N'Takeaway', 15.75, 1.50, 14.00, 2.00, 16.25, N'Cash',  25.00, 8.75, N'Completed'),
        (14, N'TXN-014', DATEADD(MINUTE, 680,  DATEADD(DAY, -2,  @Today)), 2, N'DineIn',   14.50, 0.00, 14.00, 2.03, 16.53, N'Other', 16.53, 0.00, N'Completed'),
        (15, N'TXN-015', DATEADD(MINUTE, 540,  DATEADD(DAY, -2,  @Today)), 1, N'Takeaway', 11.25, 0.00, 14.00, 1.58, 12.83, N'Cash',  15.00, 2.17, N'Completed'),
        (16, N'TXN-016', DATEADD(MINUTE, 1050, DATEADD(DAY, -1,  @Today)), 2, N'DineIn',   12.25, 0.00, 14.00, 1.72, 13.97, N'Card',  13.97, 0.00, N'Cancelled'),
        (17, N'TXN-017', DATEADD(MINUTE, 525,  DATEADD(DAY, -1,  @Today)), 1, N'Takeaway', 16.00, 0.75, 14.00, 2.14, 17.39, N'Cash',  25.00, 7.61, N'Completed'),
        (18, N'TXN-018', DATEADD(MINUTE, 610,  @Today),                    2, N'DineIn',   18.25, 0.00, 14.00, 2.56, 20.81, N'Card',  20.81, 0.00, N'Refunded'),
        (19, N'TXN-019', DATEADD(MINUTE, 560,  @Today),                    1, N'Takeaway', 13.00, 1.00, 14.00, 1.68, 13.68, N'Cash',  20.00, 6.32, N'Completed'),
        (20, N'TXN-020', DATEADD(MINUTE, 645,  @Today),                    2, N'DineIn',   17.75, 0.00, 14.00, 2.49, 20.24, N'Card',  20.24, 0.00, N'Completed');
    SET IDENTITY_INSERT dbo.Sales OFF;

    INSERT INTO dbo.SaleItems (SaleId, ProductId, ProductName, UnitPrice, Quantity) VALUES
        (1,  3,  N'Caramel Latte',          4.75, 2),
        (1,  13, N'Butter Croissant',       3.25, 1),
        (2,  1,  N'Classic Espresso',       2.50, 1),
        (2,  14, N'Blueberry Muffin',       3.50, 2),
        (3,  4,  N'Cappuccino',             4.25, 1),
        (3,  11, N'Tiramisu Slice',         6.00, 1),
        (3,  7,  N'English Breakfast Tea',  3.00, 1),
        (4,  5,  N'Iced Americano',         3.75, 2),
        (4,  12, N'Chocolate Brownie',      4.00, 1),
        (5,  9,  N'Mocha Frappe',           5.50, 1),
        (5,  10, N'Caramel Frappe',         5.50, 1),
        (5,  15, N'Cinnamon Roll',          3.75, 2),
        (6,  6,  N'Iced Vanilla Latte',     5.00, 1),
        (7,  8,  N'Matcha Green Tea Latte', 4.50, 2),
        (7,  3,  N'Caramel Latte',          4.75, 1),
        (8,  2,  N'Double Shot Espresso',   3.50, 1),
        (8,  13, N'Butter Croissant',       3.25, 2),
        (8,  7,  N'English Breakfast Tea',  3.00, 1),
        (9,  1,  N'Classic Espresso',       2.50, 3),
        (9,  14, N'Blueberry Muffin',       3.50, 1),
        (10, 4,  N'Cappuccino',             4.25, 2),
        (10, 11, N'Tiramisu Slice',         6.00, 1),
        (10, 12, N'Chocolate Brownie',      4.00, 1),
        (11, 5,  N'Iced Americano',         3.75, 1),
        (11, 9,  N'Mocha Frappe',           5.50, 1),
        (12, 6,  N'Iced Vanilla Latte',     5.00, 2),
        (12, 15, N'Cinnamon Roll',          3.75, 1),
        (13, 3,  N'Caramel Latte',          4.75, 1),
        (13, 8,  N'Matcha Green Tea Latte', 4.50, 1),
        (13, 13, N'Butter Croissant',       3.25, 2),
        (14, 10, N'Caramel Frappe',         5.50, 2),
        (14, 14, N'Blueberry Muffin',       3.50, 1),
        (15, 2,  N'Double Shot Espresso',   3.50, 2),
        (15, 4,  N'Cappuccino',             4.25, 1),
        (16, 1,  N'Classic Espresso',       2.50, 1),
        (16, 11, N'Tiramisu Slice',         6.00, 1),
        (16, 15, N'Cinnamon Roll',          3.75, 1),
        (17, 6,  N'Iced Vanilla Latte',     5.00, 1),
        (17, 12, N'Chocolate Brownie',      4.00, 2),
        (17, 7,  N'English Breakfast Tea',  3.00, 1),
        (18, 3,  N'Caramel Latte',          4.75, 2),
        (18, 9,  N'Mocha Frappe',           5.50, 1),
        (18, 13, N'Butter Croissant',       3.25, 1),
        (19, 4,  N'Cappuccino',             4.25, 2),
        (19, 8,  N'Matcha Green Tea Latte', 4.50, 1),
        (20, 6,  N'Iced Vanilla Latte',     5.00, 2),
        (20, 11, N'Tiramisu Slice',         6.00, 1),
        (20, 15, N'Cinnamon Roll',          3.75, 1);
END
GO
