// SPDX-License-Identifier: Apache-2.0


namespace FlowOS.Web.Scheduling;

// One part of a class as the wizard holds it. LeaderId null on a part after the first means «whoever leads the class»: the teacher is chosen at step 4, after the parts.
public sealed record WizardPart(string Discipline, Guid? LeaderId, int Minutes);
