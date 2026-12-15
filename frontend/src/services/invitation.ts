import { apiFetch } from "./api";
import type {
  InviteUserRequest,
  InviteUserResponse,
  ValidateInvitationResponse,
  AcceptInvitationRequest,
  AcceptInvitationResponse,
} from "../types/invitation";

export function inviteUser(
  request: InviteUserRequest
): Promise<InviteUserResponse> {
  return apiFetch<InviteUserResponse>("/invitations", {
    method: "POST",
    body: request,
  });
}

export function validateInvitation(
  token: string
): Promise<ValidateInvitationResponse> {
  return apiFetch<ValidateInvitationResponse>(
    `/invitations/validate?token=${encodeURIComponent(token)}`
  );
}

export function acceptInvitation(
  request: AcceptInvitationRequest
): Promise<AcceptInvitationResponse> {
  return apiFetch<AcceptInvitationResponse>("/invitations/accept", {
    method: "POST",
    body: request,
  });
}
