using System;

namespace C6.Exceptions;

public class NotFoundException(string message) : Exception(message);