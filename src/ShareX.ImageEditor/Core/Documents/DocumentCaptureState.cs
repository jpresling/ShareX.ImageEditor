#region License Information (GPL v3)

/*
    ShareX.ImageEditor - The UI-agnostic Editor library for ShareX
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

namespace ShareX.ImageEditor.Core.Documents;

/// <summary>Capture never implicitly commits or cancels a user's unfinished edit.</summary>
public readonly record struct DocumentCaptureState(
    bool TextEditing = false, bool PointerInteraction = false, bool PendingCrop = false,
    bool EffectPreview = false, bool ModalEdit = false)
{
    public void EnsureReady()
    {
        if (TextEditing || PointerInteraction || PendingCrop || EffectPreview || ModalEdit)
            throw new InvalidOperationException("Finish or cancel text, pointer, crop, effect and modal edits before capturing the document.");
    }
}
