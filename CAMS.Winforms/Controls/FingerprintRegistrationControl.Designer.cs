namespace CAMS.Winforms.Controls;

partial class FingerprintRegistrationControl
{
	private TableLayoutPanel layout;
	private Label lblTitle;
	private Label lblInstructions;
	private TableLayoutPanel searchPanel;
	private TextBox txtSearch;
	private Button btnSearch;
	private DataGridView dgvMembers;
	private Label lblStatus;
	private TableLayoutPanel footer;
	private Button btnPrevious;
	private Button btnNext;
	private Label lblPage;
	private Button btnEnroll;

	private void InitializeComponent()
	{
		layout = new TableLayoutPanel();
		lblTitle = new Label();
		lblInstructions = new Label();
		searchPanel = new TableLayoutPanel();
		txtSearch = new TextBox();
		btnSearch = new Button();
		dgvMembers = new DataGridView();
		lblStatus = new Label();
		footer = new TableLayoutPanel();
		btnPrevious = new Button();
		btnNext = new Button();
		lblPage = new Label();
		btnEnroll = new Button();
		layout.SuspendLayout();
		searchPanel.SuspendLayout();
		((System.ComponentModel.ISupportInitialize)dgvMembers).BeginInit();
		footer.SuspendLayout();
		SuspendLayout();

		layout.ColumnCount = 1;
		layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		layout.RowCount = 6;
		layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
		layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
		layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
		layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
		layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
		layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
		layout.Dock = DockStyle.Fill;
		layout.Padding = new Padding(16);
		layout.Controls.Add(lblTitle, 0, 0);
		layout.Controls.Add(lblInstructions, 0, 1);
		layout.Controls.Add(searchPanel, 0, 2);
		layout.Controls.Add(dgvMembers, 0, 3);
		layout.Controls.Add(lblStatus, 0, 4);
		layout.Controls.Add(footer, 0, 5);

		lblTitle.Text = "Fingerprint Registration";
		lblTitle.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
		lblTitle.Dock = DockStyle.Fill;
		lblTitle.TextAlign = ContentAlignment.MiddleLeft;
		lblInstructions.Text = "Search for a member, select their row, then register a finger using the connected Futronic scanner.";
		lblInstructions.Dock = DockStyle.Fill;
		lblInstructions.TextAlign = ContentAlignment.MiddleLeft;

		searchPanel.ColumnCount = 2;
		searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		searchPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
		searchPanel.RowCount = 1;
		searchPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
		searchPanel.Dock = DockStyle.Fill;
		searchPanel.Margin = Padding.Empty;
		searchPanel.Controls.Add(txtSearch, 0, 0);
		searchPanel.Controls.Add(btnSearch, 1, 0);
		txtSearch.Name = "txtSearch";
		txtSearch.Dock = DockStyle.Fill;
		txtSearch.PlaceholderText = "Search by first name, last name, or mobile number";
		txtSearch.AccessibleName = "Member name or mobile number";
		txtSearch.Margin = new Padding(3, 7, 8, 3);
		txtSearch.TabIndex = 0;
		txtSearch.KeyDown += txtSearch_KeyDown;
		btnSearch.Name = "btnSearch";
		btnSearch.Text = "Search / Refresh";
		btnSearch.Dock = DockStyle.Fill;
		btnSearch.TabIndex = 1;
		btnSearch.Click += btnSearch_Click;

		dgvMembers.Name = "dgvMembers";
		dgvMembers.Dock = DockStyle.Fill;
		dgvMembers.AutoGenerateColumns = false;
		dgvMembers.ReadOnly = true;
		dgvMembers.AllowUserToAddRows = false;
		dgvMembers.AllowUserToDeleteRows = false;
		dgvMembers.AllowUserToResizeRows = false;
		dgvMembers.MultiSelect = false;
		dgvMembers.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
		dgvMembers.RowHeadersVisible = false;
		dgvMembers.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
		dgvMembers.BackgroundColor = SystemColors.Window;
		dgvMembers.TabIndex = 2;
		dgvMembers.Columns.AddRange(
			new DataGridViewTextBoxColumn
			{
				Name = "colMember", HeaderText = "Member", FillWeight = 50,
				SortMode = DataGridViewColumnSortMode.NotSortable
			},
			new DataGridViewTextBoxColumn
			{
				Name = "colMobile", HeaderText = "Mobile Number", FillWeight = 30,
				SortMode = DataGridViewColumnSortMode.NotSortable
			},
			new DataGridViewTextBoxColumn
			{
				Name = "colStatus", HeaderText = "Status", FillWeight = 20,
				SortMode = DataGridViewColumnSortMode.NotSortable
			});
		dgvMembers.SelectionChanged += dgvMembers_SelectionChanged;
		dgvMembers.CellDoubleClick += dgvMembers_CellDoubleClick;

		lblStatus.Name = "lblStatus";
		lblStatus.Dock = DockStyle.Fill;
		lblStatus.Text = "Select an active member to register a fingerprint.";
		lblStatus.TextAlign = ContentAlignment.MiddleLeft;
		lblStatus.AutoEllipsis = true;

		footer.ColumnCount = 4;
		footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
		footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
		footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
		footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
		footer.RowCount = 1;
		footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
		footer.Dock = DockStyle.Fill;
		footer.Margin = Padding.Empty;
		footer.Controls.Add(btnPrevious, 0, 0);
		footer.Controls.Add(btnNext, 1, 0);
		footer.Controls.Add(lblPage, 2, 0);
		footer.Controls.Add(btnEnroll, 3, 0);
		btnPrevious.Name = "btnPrevious";
		btnPrevious.Text = "Previous";
		btnPrevious.Dock = DockStyle.Fill;
		btnPrevious.Enabled = false;
		btnPrevious.TabIndex = 3;
		btnPrevious.Click += btnPrevious_Click;
		btnNext.Name = "btnNext";
		btnNext.Text = "Next";
		btnNext.Dock = DockStyle.Fill;
		btnNext.Enabled = false;
		btnNext.TabIndex = 4;
		btnNext.Click += btnNext_Click;
		lblPage.Name = "lblPage";
		lblPage.Dock = DockStyle.Fill;
		lblPage.TextAlign = ContentAlignment.MiddleCenter;
		btnEnroll.Name = "btnEnroll";
		btnEnroll.Text = "Register Fingerprint";
		btnEnroll.Dock = DockStyle.Fill;
		btnEnroll.Enabled = false;
		btnEnroll.TabIndex = 5;
		btnEnroll.Click += btnEnroll_Click;

		AutoScaleDimensions = new SizeF(7F, 15F);
		AutoScaleMode = AutoScaleMode.Font;
		Controls.Add(layout);
		Name = "FingerprintRegistrationControl";
		Size = new Size(850, 550);
		layout.ResumeLayout(false);
		searchPanel.ResumeLayout(false);
		searchPanel.PerformLayout();
		((System.ComponentModel.ISupportInitialize)dgvMembers).EndInit();
		footer.ResumeLayout(false);
		ResumeLayout(false);
	}
}
