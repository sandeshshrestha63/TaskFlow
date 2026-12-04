using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    public class EmployeeService
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public EmployeeService(AppDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public async Task<List<Employee>> GetAllEmployees(int CompanyId)
        {
            return await _context.Employees.Where(a => a.CompanyId == CompanyId).Include(e => e.Company).ToListAsync();
        }

        public async Task<Employee?> GetEmployeeById(int id)
        {
            return await _context.Employees.Include(e => e.Company).FirstOrDefaultAsync(e => e.Id == id);
        }

        // Names and email. The email is also the login's user name, so both change together or not at all.
        // Returns an error message, or null when saved. The company filter keeps this to the admin's own company.
        public async Task<string?> UpdateEmployee(int id, string firstName, string lastName, string email)
        {
            var existing = await _context.Employees.FindAsync(id);
            if (existing == null)
                return "Employee not found.";
            var user = existing.ApplicationUserId == null ? null : await _userManager.FindByIdAsync(existing.ApplicationUserId);

            await using var transaction = await _context.Database.BeginTransactionAsync();
            existing.FirstName = firstName;
            existing.LastName = lastName;
            if (user != null)
                user.FullName = $"{firstName} {lastName}"; // the name in the sidebar and menus

            email = email.Trim();
            if (!string.Equals(existing.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                if (user != null)
                {
                    if (await _userManager.FindByEmailAsync(email) != null)
                        return "Another account already uses this email.";

                    // Both rotate the security stamp, so the person's open sessions end and they log in with the new email.
                    var result = await _userManager.SetEmailAsync(user, email);
                    if (result.Succeeded)
                        result = await _userManager.SetUserNameAsync(user, email);
                    if (!result.Succeeded)
                        return result.Errors.First().Description;
                }
                existing.Email = email;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }

        // A person changing their own name: on their login (sidebar, menus) and their employee record, if they have one.
        public async Task UpdateOwnNameAsync(ApplicationUser user, string firstName, string lastName)
        {
            user.FullName = $"{firstName} {lastName}";
            var employee = await _context.Employees.FirstOrDefaultAsync(e => e.ApplicationUserId == user.Id);
            if (employee != null)
                (employee.FirstName, employee.LastName) = (firstName, lastName);
            await _userManager.UpdateAsync(user); // saves the shared context, employee included
        }

        // From the link sent to the new address: the token proves the person reads that mailbox, and is tied to that address.
        // Login name and employee email move with it. Returns an error message, or null when changed.
        public async Task<string?> ConfirmEmailChangeAsync(ApplicationUser user, string newEmail, string token)
        {
            if (await _userManager.FindByEmailAsync(newEmail) is { } other && other.Id != user.Id)
                return "Another account already uses this email.";

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var result = await _userManager.ChangeEmailAsync(user, newEmail, token); // also marks it confirmed
            if (result.Succeeded)
                result = await _userManager.SetUserNameAsync(user, newEmail);
            if (!result.Succeeded)
                return result.Errors.Any(e => e.Code == "InvalidToken")
                    ? "This link is invalid or has expired. Ask for a new one from your profile."
                    : result.Errors.First().Description;

            var employee = await _context.Employees.FirstOrDefaultAsync(e => e.ApplicationUserId == user.Id);
            if (employee != null)
                employee.Email = newEmail;
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
    }
}
