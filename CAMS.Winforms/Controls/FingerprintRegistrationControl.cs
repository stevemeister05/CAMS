using CAMS.Application.Common.Pagination;
using CAMS.Application.Member.DTOs;
using CAMS.Winforms.Services;

namespace CAMS.Winforms.Controls;

public partial class FingerprintRegistrationControl : UserControl
{
	private readonly MemberApiService? _memberService;
	private readonly CancellationTokenSource _lifetime = new();
	private PagedResult<MemberResponse>? _members;
	private string? _search;
	private bool _isLoading;
	private bool _disposed;

	public event EventHandler<MemberResponse>? EnrollmentRequested;

	public FingerprintRegistrationControl()
	{
		InitializeComponent();
	}

	public FingerprintRegistrationControl(MemberApiService memberService) : this()
	{
		_memberService = memberService;
	}

	protected override async void OnLoad(EventArgs e)
	{
		base.OnLoad(e);
		if (!DesignMode && _memberService is not null)
		{
			await LoadMembersAsync(1);
		}
	}

	private async Task LoadMembersAsync(int page)
	{
		if (_isLoading || _memberService is null || _lifetime.IsCancellationRequested)
		{
			return;
		}

		SetLoading(true);
		lblStatus.Text = "Loading members...";
		try
		{
			var members = await _memberService.SearchAsync(
				_search, page, cancellationToken: _lifetime.Token);

			if (IsDisposed || _lifetime.IsCancellationRequested)
			{
				return;
			}

			_members = members;
			dgvMembers.Rows.Clear();
			foreach (var member in members.Items)
			{
				var row = dgvMembers.Rows[dgvMembers.Rows.Add(
					member.FullName, member.MobileNumber, member.IsActive ? "Active" : "Inactive")];
				row.Tag = member;
			}

			dgvMembers.ClearSelection();
			lblPage.Text = members.TotalCount == 0
				? "No members"
				: $"Page {members.Page} of {members.TotalPages} ({members.TotalCount} members)";
			lblStatus.Text = members.Items.Count == 0
				? "No members found. Try another name or mobile number."
				: "Select an active member, then choose Register Fingerprint.";
		}
		catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
		{
			// Navigation away cancels the outstanding member search.
		}
		catch (Exception exception)
		{
			if (IsDisposed || _lifetime.IsCancellationRequested)
			{
				return;
			}

			_members = null;
			dgvMembers.Rows.Clear();
			lblPage.Text = string.Empty;
			lblStatus.Text = exception switch
			{
				HttpRequestException => "Unable to connect to the CAMS server. Please try again.",
				OperationCanceledException => "The request to the CAMS server timed out. Please try again.",
				_ => exception.Message
			};
		}
		finally
		{
			if (!IsDisposed && !_lifetime.IsCancellationRequested)
			{
				SetLoading(false);
			}
		}
	}

	private async void btnSearch_Click(object? sender, EventArgs e)
	{
		_search = txtSearch.Text.Trim();
		await LoadMembersAsync(1);
	}

	private void txtSearch_KeyDown(object? sender, KeyEventArgs e)
	{
		if (e.KeyCode == Keys.Enter)
		{
			e.SuppressKeyPress = true;
			btnSearch.PerformClick();
		}
	}

	private async void btnPrevious_Click(object? sender, EventArgs e)
	{
		if (_members is { HasPreviousPage: true })
		{
			await LoadMembersAsync(_members.Page - 1);
		}
	}

	private async void btnNext_Click(object? sender, EventArgs e)
	{
		if (_members is { HasNextPage: true })
		{
			await LoadMembersAsync(_members.Page + 1);
		}
	}

	private MemberResponse? SelectedMember =>
		dgvMembers.SelectedRows.Count == 1
			? dgvMembers.SelectedRows[0].Tag as MemberResponse
			: null;

	private void dgvMembers_SelectionChanged(object? sender, EventArgs e)
	{
		btnEnroll.Enabled = !_isLoading && SelectedMember is { IsActive: true };
		if (!_isLoading && SelectedMember is { IsActive: false })
		{
			lblStatus.Text = "This member is inactive. Activate the member before registering a fingerprint.";
		}
		else if (!_isLoading && SelectedMember is not null)
		{
			lblStatus.Text = "Choose Register Fingerprint to enroll the selected member.";
		}
	}

	private void btnEnroll_Click(object? sender, EventArgs e)
	{
		if (!_isLoading && SelectedMember is { IsActive: true } member)
		{
			EnrollmentRequested?.Invoke(this, member);
		}
	}

	private void dgvMembers_CellDoubleClick(object? sender, DataGridViewCellEventArgs e)
	{
		if (e.RowIndex >= 0)
		{
			btnEnroll.PerformClick();
		}
	}

	private void SetLoading(bool loading)
	{
		_isLoading = loading;
		txtSearch.Enabled = !loading;
		btnSearch.Enabled = !loading;
		btnSearch.Text = loading ? "Loading..." : "Search / Refresh";
		dgvMembers.Enabled = !loading;
		btnPrevious.Enabled = !loading && _members is { HasPreviousPage: true };
		btnNext.Enabled = !loading && _members is { HasNextPage: true };
		btnEnroll.Enabled = !loading && SelectedMember is { IsActive: true };
		UseWaitCursor = loading;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			_lifetime.Cancel();
			_lifetime.Dispose();
		}

		base.Dispose(disposing);
	}
}
