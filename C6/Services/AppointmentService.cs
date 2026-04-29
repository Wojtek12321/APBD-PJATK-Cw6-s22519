using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using C6.DTOs;
using C6.Exceptions;
using C6.Models;
using System.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace C6.Services;

public class AppointmentService(IConfiguration configuration) : IAppointmentService
{
    public async Task<IEnumerable<AppointmentListDto>> GetAllAsync(string? status, string? patientLastName,
        CancellationToken cancellationToken)
    {
        var result = new List<AppointmentListDto>();

        var sqlBuilder = new StringBuilder("""
                                           SELECT
                                               a.IdAppointment,
                                               a.AppointmentDate,
                                               a.Status,
                                               a.Reason,
                                               p.FirstName + N' ' + p.LastName AS PatientFullName,
                                               p.Email AS PatientEmail
                                           FROM dbo.Appointments a
                                           JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                                           """);

        var conditions = new List<string>();
        var parameters = new List<SqlParameter>();

        if (!string.IsNullOrEmpty(status))
        {
            conditions.Add("a.Status = @Status");
            parameters.Add(new SqlParameter("@Status", status));
        }

        if (!string.IsNullOrEmpty(patientLastName))
        {
            conditions.Add("p.LastName = @PatientLastName");
            parameters.Add(new SqlParameter("@PatientLastName", patientLastName));
        }

        if (conditions.Count > 0)
        {
            sqlBuilder.Append(" WHERE ");
            sqlBuilder.Append(string.Join(" AND ", conditions));
        }

        sqlBuilder.Append(" ORDER BY a.AppointmentDate;");


        await using var connection = new SqlConnection(configuration.GetConnectionString("DefaultConnection"));
        await using var command = new SqlCommand(sqlBuilder.ToString(), connection);

        command.Parameters.AddRange(parameters.ToArray());

        await connection.OpenAsync(cancellationToken);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new AppointmentListDto()
            {
                IdAppointment = reader.GetInt32(0),
                AppointmentDate = reader.GetDateTime(1),
                Status = reader.GetString(2),
                Reason = reader.GetString(3),
                PatientFullName = reader.GetString(4),
                PatientEmail = reader.GetString(5),
            });

        }


        return result;
    }

    public async Task<AppointmentDetailsDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var sqlBuilder = new StringBuilder("""
                                           SELECT
                                               a.IdAppointment,
                                               a.IdPatient,
                                               a.IdDoctor,
                                               p.FirstName + N' ' + p.LastName AS PatientFullName,
                                               p.Email,
                                               p.PhoneNumber,
                                               d.LicenseNumber,
                                               a.InternalNotes,
                                               a.AppointmentDate
                                           FROM dbo.Appointments a
                                           JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                                           JOIN dbo.Doctors d ON d.IdDoctor = a.IdDoctor
                                           WHERE a.IdAppointment = @Id;

                                           """);

        await using var connection = new SqlConnection(configuration.GetConnectionString("DefaultConnection"));
        await using var command = new SqlCommand(sqlBuilder.ToString(), connection);

        command.Parameters.AddWithValue("@Id", id);

        await connection.OpenAsync(cancellationToken);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
            throw new NotFoundException("Appointment not found");
        
        return new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(0),
            IdPatient = reader.GetInt32(1),
            IdDoctor = reader.GetInt32(2),
            PatientFullName = reader.GetString(3),
            PatientEmail = reader.GetString(4),
            PhoneNumber = reader.GetString(5),
            LicenseNumber = reader.GetString(6),
            InternalNotes = reader.IsDBNull(7) ? null : reader.GetString(7),
            AppointmentDate = reader.GetDateTime(8)
        };
    }

    public async Task<CreateAppointmentRequestDto> AddAsync(CreateAppointmentRequestDto dto,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(configuration.GetConnectionString("DefaultConnection"));
        await using var command = new SqlCommand();

        await connection.OpenAsync(cancellationToken);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        command.Connection = connection;
        command.Transaction = (SqlTransaction)transaction;


        try
        {

            if (dto.AppointmentDate < DateTime.Now)
                throw new ConflictException("Appointment date cannot be in the past");

            if (string.IsNullOrWhiteSpace(dto.Reason))
                throw new ConflictException("Reason cannot be empty");

            if (dto.Reason.Length > 250)
                throw new ConflictException("Reason max 250 characters");

            command.CommandText = """
                                      SELECT 1 FROM Patients
                                      WHERE IdPatient = @IdPatient AND IsActive = 1
                                  """;
            command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);

            var patientExists = await command.ExecuteScalarAsync(cancellationToken);

            if (patientExists is null)
            {
                throw new ConflictException("Patient not found");
            }

            command.Parameters.Clear();

            command.CommandText = """
                                      SELECT 1 FROM Doctors
                                      WHERE IdDoctor = @IdDoctor AND IsActive = 1
                                  """;
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);

            var doctorExists = await command.ExecuteScalarAsync(cancellationToken);

            if (doctorExists is null)
            {
                throw new ConflictException("Doctor not found");
            }

            command.Parameters.Clear();

            command.CommandText = """
                                      SELECT 1 FROM Appointments
                                      WHERE IdDoctor = @IdDoctor
                                        AND AppointmentDate = @Date
                                        AND Status = 'Scheduled'
                                  """;

            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@Date", dto.AppointmentDate);

            var conflict = await command.ExecuteScalarAsync(cancellationToken);

            if (conflict is not null)
                throw new ConflictException("Doctor already has appointment at this time");

            command.Parameters.Clear();


            command.CommandText = """
                                      INSERT INTO Appointments
                                      (IdPatient, IdDoctor, AppointmentDate, Status, Reason)
                                      OUTPUT INSERTED.IdAppointment
                                      VALUES (@IdPatient, @IdDoctor, @Date, 'Scheduled', @Reason)
                                  """;

            command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@Date", dto.AppointmentDate);
            command.Parameters.AddWithValue("@Reason", dto.Reason);

            var id = (int)await command.ExecuteScalarAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return new CreateAppointmentRequestDto()
            {
                IdPatient = dto.IdPatient,
                IdDoctor = dto.IdDoctor,
                AppointmentDate = dto.AppointmentDate,
                Reason = dto.Reason
            };

        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

    }

    public async Task UpdateAsync(int id, UpdateAppointmentRequestDto dto,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(configuration.GetConnectionString("DefaultConnection"));
        await using var command = new SqlCommand();

        await connection.OpenAsync(cancellationToken);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        command.Connection = connection;
        command.Transaction = (SqlTransaction)transaction;
        
        try
        {
            var allowedStatuses = new[] { "Scheduled", "Completed", "Cancelled" };
            
            if (!allowedStatuses.Contains(dto.Status))
                throw new ConflictException("Invalid status");
            
            command.CommandText = """
                                  SELECT Status FROM Appointments
                                  WHERE IdAppointment = @Id
                                  """;

            command.Parameters.AddWithValue("@Id", id);

            var statusObj = await command.ExecuteScalarAsync(cancellationToken);
            var currentStatus = statusObj.ToString();
            
            if (statusObj is null)
                throw new NotFoundException("Appointment not found");
            
            if (currentStatus == "Completed")
                throw new ConflictException("Cannot modify a completed appointment");
            
            command.Parameters.Clear();
            
            command.CommandText = """
                                      SELECT 1 FROM Patients
                                      WHERE IdPatient = @IdPatient AND IsActive = 1
                                  """;
            command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);

            var patientExists = await command.ExecuteScalarAsync(cancellationToken);

            if (patientExists is null)
            {
                throw new ConflictException("Patient not found");
            }

            command.Parameters.Clear();

            command.CommandText = """
                                      SELECT 1 FROM Doctors
                                      WHERE IdDoctor = @IdDoctor AND IsActive = 1
                                  """;
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);

            var doctorExists = await command.ExecuteScalarAsync(cancellationToken);

            if (doctorExists is null)
            {
                throw new ConflictException("Doctor not found");
            }

            command.Parameters.Clear();
            
            command.CommandText = """
                                  SELECT 1 FROM Appointments
                                  WHERE IdDoctor = @IdDoctor
                                    AND AppointmentDate = @Date
                                    AND IdAppointment <> @Id
                                    AND Status = 'Scheduled'
                                  """;

            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@Date", dto.AppointmentDate);
            command.Parameters.AddWithValue("@Id", id);

            var conflict = await command.ExecuteScalarAsync(cancellationToken);

            if (conflict is not null)
                throw new ConflictException("Doctor already has appointment at this time");

            command.Parameters.Clear();
            
            command.CommandText = """
                                  UPDATE Appointments
                                  SET IdPatient = @IdPatient,
                                      IdDoctor = @IdDoctor,
                                      AppointmentDate = @Date,
                                      Status = @Status,
                                      Reason = @Reason,
                                      InternalNotes = @InternalNotes
                                  WHERE IdAppointment = @Id
                                  """;

            command.Parameters.AddWithValue("@Id", id);
            command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@Date", dto.AppointmentDate);
            command.Parameters.AddWithValue("@Status", dto.Status);
            command.Parameters.AddWithValue("@Reason", dto.Reason);
            command.Parameters.AddWithValue("@InternalNotes",
                (object?)dto.InternalNotes ?? DBNull.Value);

            await command.ExecuteNonQueryAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(configuration.GetConnectionString("DefaultConnection"));
        await using var command = new SqlCommand();
        
        command.Connection = connection;

        await connection.OpenAsync(cancellationToken);
        
        command.CommandText = """
                                  SELECT Status 
                                  FROM Appointments 
                                  WHERE IdAppointment = @Id
                              """;

        command.Parameters.AddWithValue("@Id", id);

        var exists = await command.ExecuteScalarAsync(cancellationToken);

        if (exists is null)
            throw new NotFoundException("Appointment not found");

        var status = exists.ToString();
        
        if (status == "Completed")
            throw new ConflictException("Cannot delete completed appointment");

        command.Parameters.Clear();
        
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        command.Transaction = (SqlTransaction)transaction;
        
        
        try
        {
            command.CommandText = """
                                      DELETE FROM Appointments
                                      WHERE IdAppointment = @Id
                                  """;
            command.Parameters.AddWithValue("@Id", id);
            await command.ExecuteNonQueryAsync(cancellationToken);
            
            command.Parameters.Clear();
            
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}