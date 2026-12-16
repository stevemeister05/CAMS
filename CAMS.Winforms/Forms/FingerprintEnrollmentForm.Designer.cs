namespace CAMS.Winforms.Forms
{
	partial class FingerprintEnrollmentForm
	{
		/// <summary>
		/// Required designer variable.
		/// </summary>
		private System.ComponentModel.IContainer components = null;

		/// <summary>
		/// Clean up any resources being used.
		/// </summary>
		/// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				DisposePreview();
				components?.Dispose();
			}
			base.Dispose(disposing);
		}

		#region Windows Form Designer generated code

		/// <summary>
		/// Required method for Designer support - do not modify
		/// the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			components = new System.ComponentModel.Container();
			lblMember = new Label();
			lblMemberValue = new Label();
			lblFinger = new Label();
			cmbFinger = new ComboBox();
			lblStatusCaption = new Label();
			lblStatus = new Label();
			lblQualityCaption = new Label();
			lblQuality = new Label();
			prgEnrollment = new ProgressBar();
			btnStart = new Button();
			btnCancel = new Button();
			grpPreview = new GroupBox();
			picFingerprintPreview = new PictureBox();
			lblPreviewState = new Label();
			lblPreviewGuidance = new Label();
			lblCoverageNote = new Label();
			tmrPreview = new System.Windows.Forms.Timer(components);
			grpPreview.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)picFingerprintPreview).BeginInit();
			SuspendLayout();
			// 
			// lblMember
			// 
			lblMember.AutoSize = true;
			lblMember.Location = new Point(24, 24);
			lblMember.Name = "lblMember";
			lblMember.Size = new Size(55, 15);
			lblMember.TabIndex = 0;
			lblMember.Text = "Member:";
			// 
			// lblMemberValue
			// 
			lblMemberValue.AutoEllipsis = true;
			lblMemberValue.Location = new Point(100, 24);
			lblMemberValue.Name = "lblMemberValue";
			lblMemberValue.Size = new Size(716, 23);
			lblMemberValue.TabIndex = 1;
			lblMemberValue.Text = "Member";
			// 
			// lblFinger
			// 
			lblFinger.AutoSize = true;
			lblFinger.Location = new Point(24, 60);
			lblFinger.Name = "lblFinger";
			lblFinger.Size = new Size(43, 15);
			lblFinger.TabIndex = 2;
			lblFinger.Text = "Finger:";
			// 
			// cmbFinger
			// 
			cmbFinger.DropDownStyle = ComboBoxStyle.DropDownList;
			cmbFinger.FormattingEnabled = true;
			cmbFinger.Location = new Point(100, 56);
			cmbFinger.Name = "cmbFinger";
			cmbFinger.Size = new Size(220, 23);
			cmbFinger.TabIndex = 3;
			// 
			// lblStatusCaption
			// 
			lblStatusCaption.AutoSize = true;
			lblStatusCaption.Location = new Point(368, 110);
			lblStatusCaption.Name = "lblStatusCaption";
			lblStatusCaption.Size = new Size(42, 15);
			lblStatusCaption.TabIndex = 4;
			lblStatusCaption.Text = "Status:";
			// 
			// lblStatus
			// 
			lblStatus.Location = new Point(368, 137);
			lblStatus.Name = "lblStatus";
			lblStatus.Size = new Size(448, 60);
			lblStatus.Font = new Font("Segoe UI", 11F);
			lblStatus.TabIndex = 5;
			lblStatus.Text = "Ready to enroll.";
			// 
			// lblQualityCaption
			// 
			lblQualityCaption.AutoSize = true;
			lblQualityCaption.Location = new Point(368, 216);
			lblQualityCaption.Name = "lblQualityCaption";
			lblQualityCaption.Size = new Size(48, 15);
			lblQualityCaption.TabIndex = 6;
			lblQualityCaption.Text = "Final quality:";
			// 
			// lblQuality
			// 
			lblQuality.AutoSize = true;
			lblQuality.Location = new Point(456, 216);
			lblQuality.Name = "lblQuality";
			lblQuality.Size = new Size(38, 15);
			lblQuality.TabIndex = 7;
			lblQuality.Text = "—";
			// 
			// prgEnrollment
			// 
			prgEnrollment.Location = new Point(24, 472);
			prgEnrollment.Name = "prgEnrollment";
			prgEnrollment.Size = new Size(792, 12);
			prgEnrollment.Style = ProgressBarStyle.Marquee;
			prgEnrollment.TabIndex = 8;
			prgEnrollment.Visible = false;
			// 
			// btnStart
			// 
			btnStart.Location = new Point(448, 504);
			btnStart.Name = "btnStart";
			btnStart.Size = new Size(182, 36);
			btnStart.TabIndex = 9;
			btnStart.Text = "Start Enrollment";
			btnStart.UseVisualStyleBackColor = true;
			// 
			// btnCancel
			// 
			btnCancel.Location = new Point(644, 504);
			btnCancel.Name = "btnCancel";
			btnCancel.Size = new Size(172, 36);
			btnCancel.TabIndex = 10;
			btnCancel.Text = "Cancel";
			btnCancel.UseVisualStyleBackColor = true;
			//
			// grpPreview
			//
			grpPreview.Controls.Add(picFingerprintPreview);
			grpPreview.Location = new Point(24, 100);
			grpPreview.Name = "grpPreview";
			grpPreview.Size = new Size(320, 356);
			grpPreview.TabIndex = 11;
			grpPreview.TabStop = false;
			grpPreview.Text = "Live fingerprint image";
			//
			// picFingerprintPreview
			//
			picFingerprintPreview.BackColor = Color.White;
			picFingerprintPreview.BorderStyle = BorderStyle.FixedSingle;
			picFingerprintPreview.Controls.Add(lblPreviewState);
			picFingerprintPreview.Location = new Point(12, 26);
			picFingerprintPreview.Name = "picFingerprintPreview";
			picFingerprintPreview.Size = new Size(296, 316);
			picFingerprintPreview.SizeMode = PictureBoxSizeMode.Zoom;
			picFingerprintPreview.TabStop = false;
			picFingerprintPreview.AccessibleName = "Live image of the finger touching the scanner";
			//
			// lblPreviewState
			//
			lblPreviewState.BackColor = Color.White;
			lblPreviewState.Dock = DockStyle.Fill;
			lblPreviewState.ForeColor = SystemColors.GrayText;
			lblPreviewState.Name = "lblPreviewState";
			lblPreviewState.Padding = new Padding(24);
			lblPreviewState.Text = "Start enrollment to see the live fingerprint image.";
			lblPreviewState.TextAlign = ContentAlignment.MiddleCenter;
			//
			// lblPreviewGuidance
			//
			lblPreviewGuidance.Font = new Font("Segoe UI", 11F);
			lblPreviewGuidance.Location = new Point(368, 264);
			lblPreviewGuidance.Name = "lblPreviewGuidance";
			lblPreviewGuidance.Size = new Size(448, 80);
			lblPreviewGuidance.Text = "Center the pad of your finger on the scanner. Hold still during each capture, and lift your finger when prompted.";
			//
			// lblCoverageNote
			//
			lblCoverageNote.ForeColor = SystemColors.GrayText;
			lblCoverageNote.Location = new Point(368, 364);
			lblCoverageNote.Name = "lblCoverageNote";
			lblCoverageNote.Size = new Size(448, 92);
			lblCoverageNote.Text = "This view shows current sensor contact. Blank areas may indicate missing contact. It does not mark which parts of the finger have been enrolled across captures.";
			//
			// tmrPreview
			//
			tmrPreview.Interval = 75;
			tmrPreview.Tick += tmrPreview_Tick;
			// 
			// FingerprintEnrollmentForm
			// 
			AutoScaleDimensions = new SizeF(7F, 15F);
			AutoScaleMode = AutoScaleMode.Font;
			AcceptButton = btnStart;
			ClientSize = new Size(840, 564);
			Controls.Add(grpPreview);
			Controls.Add(lblPreviewGuidance);
			Controls.Add(lblCoverageNote);
			Controls.Add(btnCancel);
			Controls.Add(btnStart);
			Controls.Add(prgEnrollment);
			Controls.Add(lblQuality);
			Controls.Add(lblQualityCaption);
			Controls.Add(lblStatus);
			Controls.Add(lblStatusCaption);
			Controls.Add(cmbFinger);
			Controls.Add(lblFinger);
			Controls.Add(lblMemberValue);
			Controls.Add(lblMember);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			MaximizeBox = false;
			MinimizeBox = false;
			Name = "FingerprintEnrollmentForm";
			ShowInTaskbar = false;
			StartPosition = FormStartPosition.CenterParent;
			Text = "Fingerprint Registration";
			grpPreview.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)picFingerprintPreview).EndInit();
			ResumeLayout(false);
			PerformLayout();
		}

		#endregion

		private Label lblMember;
		private Label lblMemberValue;
		private Label lblFinger;
		private ComboBox cmbFinger;
		private Label lblStatusCaption;
		private Label lblStatus;
		private Label lblQualityCaption;
		private Label lblQuality;
		private ProgressBar prgEnrollment;
		private Button btnStart;
		private Button btnCancel;
		private GroupBox grpPreview;
		private PictureBox picFingerprintPreview;
		private Label lblPreviewState;
		private Label lblPreviewGuidance;
		private Label lblCoverageNote;
		private System.Windows.Forms.Timer tmrPreview;
	}
}
