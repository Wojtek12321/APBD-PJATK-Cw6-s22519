using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using C6.DTOs;

namespace C6.Services;

public interface IAppointmentService
{
    Task<IEnumerable<AppointmentListDto>> GetAllAsync(string? status, string? patientLastName, CancellationToken cancellationToken);
    Task<AppointmentDetailsDto> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<CreateAppointmentRequestDto> AddAsync(CreateAppointmentRequestDto dto, CancellationToken cancellationToken = default);
    Task UpdateAsync(int id, UpdateAppointmentRequestDto dto, CancellationToken cancellationToken = default);
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}