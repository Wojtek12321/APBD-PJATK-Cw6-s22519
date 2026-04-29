using System;
using System.Threading;
using System.Threading.Tasks;
using C6.DTOs;
using C6.Exceptions;
using C6.Services;
using Microsoft.AspNetCore.Mvc;

namespace C6.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AppointmentsController(IAppointmentService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status,
        [FromQuery] string? patientLastName,
        CancellationToken cancellationToken
    )
    {
        return Ok(await service.GetAllAsync(status, patientLastName, cancellationToken));
    }
    
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.GetByIdAsync(id, cancellationToken));
        }
        catch (NotFoundException e)
        {
            return NotFound(new ErrorResponseDto { Message = e.Message });
        }
    }

    
    [HttpPost]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateAppointmentRequestDto dto,
        CancellationToken cancellationToken)
    {
        try
        {
            var id = await service.AddAsync(dto, cancellationToken);

            return CreatedAtAction(
                nameof(GetByIdAsync),
                new { id },
                new { id }
            );
        }
        catch (ArgumentException e)
        {
            return BadRequest(new ErrorResponseDto { Message = e.Message });
        }
        catch (ConflictException e)
        {
            return Conflict(new ErrorResponseDto { Message = e.Message });
        }
    }

    
    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateAsync(
        int id,
        UpdateAppointmentRequestDto dto,
        CancellationToken cancellationToken)
    {
        try
        {
            await service.UpdateAsync(id, dto, cancellationToken);
            return NoContent();
        }
        catch (NotFoundException e)
        {
            return NotFound(new ErrorResponseDto { Message = e.Message });
        }
        catch (ArgumentException e)
        {
            return BadRequest(new ErrorResponseDto { Message = e.Message });
        }
        catch (ConflictException e)
        {
            return Conflict(new ErrorResponseDto { Message = e.Message });
        }
    }

    
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        try
        {
            await service.DeleteAsync(id, cancellationToken);
            return NoContent();
        }
        catch (NotFoundException e)
        {
            return NotFound(new ErrorResponseDto { Message = e.Message });
        }
        catch (ConflictException e)
        {
            return Conflict(new ErrorResponseDto { Message = e.Message });
        }
    }


}