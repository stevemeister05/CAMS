using CAMS.Application.OTP;
using CAMS.Domain.Entities;
using CAMS.Domain.Enums;
using CAMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CAMS.Infrastructure.Repositories;

public sealed class OtpVerificationRepository
	: Repository<OtpVerification>,
	  IOtpVerificationRepository
{
	public OtpVerificationRepository(
		CAMSDBContext context)
		: base(
			context)
	{
	}


	public async Task<OtpVerification?>
		GetLatestAsync(
			string mobileNumber,
			OtpPurpose purpose,
			CancellationToken cancellationToken = default)
	{
		return
			await DbSet
				.Where(
					x =>
						x.MobileNumber ==
							mobileNumber &&
						x.Purpose ==
							purpose)
				.OrderByDescending(
					x =>
						x.CreatedAt)
				.FirstOrDefaultAsync(
					cancellationToken);
	}
}