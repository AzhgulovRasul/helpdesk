namespace Helpdesk.Core;

public enum Role { Employee, Agent, Admin }
public enum Category { Hardware, Software, Network, Access, Other }
public enum Priority { Low, Medium, High, Critical }
public enum TicketStatus { New, InProgress, WaitingForUser, Resolved, Closed }
