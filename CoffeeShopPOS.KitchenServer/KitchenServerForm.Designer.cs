namespace CoffeeShopPOS.KitchenServer;

partial class KitchenServerForm
{
    private System.ComponentModel.IContainer components = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(1120, 720);
        MinimumSize = new Size(960, 620);
        Name = "KitchenServerForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "☕ Brew Haven – Kitchen Display TCP Server";
        ResumeLayout(false);
    }
}
