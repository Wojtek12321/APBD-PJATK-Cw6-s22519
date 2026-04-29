using System;

namespace C6.Exceptions;

public class ConflictException(string message) : Exception(message);