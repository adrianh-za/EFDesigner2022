using System;
using Ex6_Mvp.Views;
using Ex6_Mvp.Models;
using Ex6_Mvp._Repositories;

namespace Ex6_Mvp.Presenters
{
    public class MainPresenter
    {
        private readonly IMainView mainView;
        private IPetRepository repository;
        private PetView petView;
       
        public MainPresenter(IMainView mainView)
        {
            this.mainView = mainView;
            this.mainView.ShowPetView += ShowPetsView;
        }

        private void ShowPetsView(object sender, EventArgs e)
        {
            PetView view = PetView.GetInstace((MainView)mainView);
            if (ReferenceEquals(petView, view))
            {
                view.Show();
                return;
            }

            repository ??= new PetRepository();
            new PetPresenter(view, repository);
            petView = view;
        }
    }
}
